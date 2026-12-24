# Customize BaseCrud services

## When to use

- Restrict rows (tenant, owner), add filters or global search, change insert/update/patch behavior, or partial updates.

## Decision ladder (cheapest first)

1. **`customAction`** — per-call query scoping on reads and `DeactivateByIdAsync` (see below).
2. **`IFilterExpression<TEntity>`** — custom property match modes and named rules for the data table.
3. **`IGlobalFilterExpression<TEntity, TKey>`** — wire up `globalFilter` (fixed in **10.2.0**).
4. **Override a public `virtual` method** on `BaseCrudService` — when every call needs the same behavior.
5. **Wrap or add methods** — for `PatchUpdateAsync` (not `virtual`) and for `DeactivateByIdAsync` (not `virtual`, but accepts `customAction` on the base method).

---

### 1. `customAction`

On **10.2.x**, `customAction` is accepted and applied on:

| Applies | Methods |
|---|---|
| Yes | `GetAllAsync`, `GetAllAsync<TResult>`, `GetListAsync`, `GetListAsync<TResult>`, `GetFullEntityListAsync`, `GetEntityListAsync`, `GetByIdAsync`, `GetByIdAsync<TResult>`, `GetEntityByIdAsync`, `DeactivateByIdAsync` |
| No | `InsertAsync`, `UpdateAsync`, all `PatchUpdateAsync` overloads |

Runs after filters/global search (on `GetAllAsync`) and before count/paging. On `GetByIdAsync` / `GetEntityByIdAsync`, the base query is already restricted to `Id`; `customAction` further narrows the row (out of scope → no row).

**`DeactivateByIdAsync` (since 10.2.0):** the **`customAction` scope check runs first** (over untracked `DbSet`, including **deactivated** rows), **before** `CheckUpdateValidityAsync`. If the id is not in the scoped query, the call returns **`404`** `db.not-found-by-id` and the row is **not** deactivated — same response as a missing id, including when the row exists but is outside the scope.

**Writes have no `customAction`.**

- **Insert:** there is no row to load — stamp the owner on the incoming DTO in an `InsertAsync` override before calling `base.InsertAsync`. BaseCrud never sets `CreatedBy` itself, so the DTO must declare `CreatedBy` and its `InsertMappingToEntity` must copy it (the stock templates do not); otherwise new rows have a `null` owner and their creator cannot read them back.
- **Insert / update:** `InsertAsync` and `UpdateAsync` each have **DTO and entity** overloads (`TDtoFull` / `TEntity` on `BaseCrudService`). Guard **both** overloads for the same rules (or delegate one to the other).
- **Update (DTO):** scope with a read using the same `customAction`, then fail if the row is missing:

```csharp
// A missing user name must match nothing; `CreatedBy == null` would match every unowned row.
static ValueTask<IQueryable<Order>> OwnerScope(
    CrudActionContext<Order, Guid, int> ctx) =>
    ValueTask.FromResult(
        ctx.UserProfile?.UserName is { Length: > 0 } owner
            ? ctx.Queryable.Where(o => o.CreatedBy == owner)
            : ctx.Queryable.Where(o => false));

public override async Task<ServiceResult<OrderDetailsDto>> InsertAsync(
    OrderDetailsDto entity,
    IUserProfile<int>? userProfile,
    CancellationToken cancellationToken = default)
{
    if (string.IsNullOrEmpty(userProfile?.UserName))
        return BadRequest(new ValidationServiceError("An authenticated user is required", "order.owner-required"));

    entity.CreatedBy = userProfile.UserName; // OrderDetailsDto declares CreatedBy; InsertMappingToEntity copies it

    return await base.InsertAsync(entity, userProfile, cancellationToken);
}

public override async Task<ServiceResult<Order>> InsertAsync(
    Order entity,
    IUserProfile<int>? userProfile,
    CancellationToken cancellationToken = default)
{
    if (string.IsNullOrEmpty(userProfile?.UserName))
        return BadRequest(new ValidationServiceError("An authenticated user is required", "order.owner-required"));

    entity.CreatedBy = userProfile.UserName;
    return await base.InsertAsync(entity, userProfile, cancellationToken);
}

public override async Task<ServiceResult<OrderDetailsDto>> UpdateAsync(
    OrderDetailsDto entity,
    IUserProfile<int>? userProfile,
    CancellationToken cancellationToken = default)
{
    ServiceResult<Order?> scoped = await GetEntityByIdAsync(
        entity.Id, userProfile, customAction: OwnerScope, cancellationToken);

    scoped.TryGetResult(out Order? row);
    if (row is null)
        return NotFound(new NotFoundServiceError());

    return await base.UpdateAsync(entity, userProfile, cancellationToken);
}

public override async Task<ServiceResult<Order>> UpdateAsync(
    Order entity,
    IUserProfile<int>? userProfile,
    CancellationToken cancellationToken = default)
{
    ServiceResult<Order?> scoped = await GetEntityByIdAsync(
        entity.Id, userProfile, customAction: OwnerScope, cancellationToken);

    scoped.TryGetResult(out Order? row);
    if (row is null)
        return NotFound(new NotFoundServiceError());

    return await base.UpdateAsync(entity, userProfile, cancellationToken);
}
```

(`GetEntityByIdAsync` uses **`QueryableOfUntrackedActive`** and does not attach the row — safe for an ownership check before the entity `UpdateAsync` overload. It returns **`204`** when no row matches; `TryGetResult` is still `true`, so test the entity for `null`. `GetByIdAsync` returns **`404`** for the same case if you prefer.)

**Existing data:** after you add owner scoping, rows with a `null` `CreatedBy` (or your owner column) **disappear** from scoped reads. Backfill them before turning on owner filters in production.

**JSON Patch** — see §5; scope must run **before** `PatchUpdateAsync` (an `UpdateAsync` override does not run until after the patch is applied).

Per-call scoping example:

```csharp
static ValueTask<IQueryable<Order>> OwnerScope(
    CrudActionContext<Order, Guid, int> ctx) =>
    ValueTask.FromResult(
        ctx.UserProfile?.UserName is { Length: > 0 } owner
            ? ctx.Queryable.Where(o => o.CreatedBy == owner)
            : ctx.Queryable.Where(o => false));

ServiceResult<QueryResult<OrderDto>> result = await service.GetAllAsync(
    meta,
    user,
    customAction: OwnerScope);
```

`CrudActionContext<TEntity, TKey, TUserKey>` exposes:

- `Queryable`
- `UserProfile`
- `DataTableMetaData`
- `CancellationToken`

---

**Every query of this service:** override **every** public `virtual` read on `BaseCrudService<TEntity, TDto, TDtoFull, TKey, TUserKey>` (signatures from `BaseCrud.EntityFrameworkCore/BaseCrudService.cs`; substitute your closed types). By-id methods return `ServiceResult<…?>`; `TResult` overrides repeat `where TResult : class, IDataTransferObject<TEntity, TKey>` (required on override — not shortened to `class` alone). On **`ICrudService`**, `GetListAsync` / `GetListAsync<TResult>` take **non-nullable** `IUserProfile<TUserKey> userProfile` (the non-`TResult` implementation also accepts nullable, but match the interface in overrides).

```text
virtual Task<ServiceResult<QueryResult<TDto>>> GetAllAsync(
    IDataTableMetaData dataTableMeta,
    IUserProfile<TUserKey>? userProfile,
    Func<CrudActionContext<TEntity, TKey, TUserKey>, ValueTask<IQueryable<TEntity>>>? customAction = null,
    CancellationToken cancellationToken = default)

virtual Task<ServiceResult<QueryResult<TResult>>> GetAllAsync<TResult>(… same parameters …)
    where TResult : class, IDataTransferObject<TEntity, TKey>

virtual Task<ServiceResult<IAsyncEnumerable<TEntity>>> GetEntityListAsync(
    IUserProfile<TUserKey>? userProfile, … customAction …, CancellationToken cancellationToken = default)

virtual Task<ServiceResult<IAsyncEnumerable<TDto>>> GetListAsync(
    IUserProfile<TUserKey> userProfile, … customAction …, CancellationToken cancellationToken = default)

virtual Task<ServiceResult<IAsyncEnumerable<TResult>>> GetListAsync<TResult>(
    IUserProfile<TUserKey> userProfile, … customAction …, CancellationToken cancellationToken = default)
    where TResult : class, IDataTransferObject<TEntity, TKey>

virtual Task<ServiceResult<IAsyncEnumerable<TDtoFull>>> GetFullEntityListAsync(
    IUserProfile<TUserKey>? userProfile, … customAction …, CancellationToken cancellationToken = default)

virtual Task<ServiceResult<TEntity?>> GetEntityByIdAsync(TKey id, IUserProfile<TUserKey>? userProfile, …)

virtual Task<ServiceResult<TDtoFull?>> GetByIdAsync(TKey id, IUserProfile<TUserKey>? userProfile, …)

virtual Task<ServiceResult<TResult?>> GetByIdAsync<TResult>(TKey id, IUserProfile<TUserKey>? userProfile, …)
    where TResult : class, IDataTransferObject<TEntity, TKey>
```

Forward a composed `customAction` to `base` on each (do not discard the caller’s `customAction`).

`DeactivateByIdAsync` is **not** `virtual`; pass `customAction` on each delete call, or expose a guarded wrapper (§5).

```csharp
// ProductService : BaseCrudService<Product, ProductDto, ProductDetailsDto, Guid, int>
// Product has CreatedBy; IUserProfile<int> exposes UserName (not a tenant id).
static async ValueTask<IQueryable<Product>> ProductScope(
    CrudActionContext<Product, Guid, int> ctx,
    Func<CrudActionContext<Product, Guid, int>, ValueTask<IQueryable<Product>>>? callerAction)
{
    IQueryable<Product> query = callerAction != null
        ? await callerAction(ctx)
        : ctx.Queryable;

    return ctx.UserProfile?.UserName is { Length: > 0 } owner
        ? query.Where(p => p.CreatedBy == owner)
        : query.Where(p => false);
}

public override Task<ServiceResult<QueryResult<ProductDto>>> GetAllAsync(
    IDataTableMetaData meta,
    IUserProfile<int>? user,
    Func<CrudActionContext<Product, Guid, int>, ValueTask<IQueryable<Product>>>? customAction = null,
    CancellationToken cancellationToken = default)
    => base.GetAllAsync(
        meta,
        user,
        ctx => ProductScope(ctx, customAction),
        cancellationToken);
```

Apply the same `ProductScope` wrapper on the other virtual reads listed above.

---

### 2. `IFilterExpression<TEntity>`

The filter class needs a parameterless constructor (since 10.3.0 `TEntity` does not, so entities with `required` members work). Discovered from `BaseCrudServiceOptions.Assemblies`. **One** `IFilterExpression<TEntity>` per entity (two implementations → `InvalidOperationException` at startup).

```csharp
using BaseCrud.Expressions;
using BaseCrud.Expressions.Filter;

// Rules for the frontend: "inStock" (no value), "priceBetween" (PriceRange { From, To }).
public sealed class ProductFilters : IFilterExpression<Product>
{
    public Func<FilterExpressions<Product>, FilterExpressions<Product>> FilterExpressions
        => filters => filters
            .ForProperty(p => p.Name, b => b
                .HasFilter((p, value) => p.Name.ToLower().Contains(value.ToLower()),
                    ExpressionConstraintsEnum.Contains))
            .AddRule("inStock", p => p.StockQuantity > 0)
            .AddRule<PriceRange>("priceBetween", (p, range) => p.Price >= range.From && p.Price <= range.To);
}

// Public parameterless ctor required for AddRule<TFilterValue> (where TFilterValue : new()).
public sealed class PriceRange
{
    public decimal From { get; set; }
    public decimal To { get; set; }
}
```

- **`ForProperty`** — replaces the default comparison for one property + `ExpressionConstraintsEnum` (e.g. `Equals`, `DateIs`). Custom filters registered only for `Equals` do **not** apply to `dateIs` / `dateIsNot` / `dateBefore` / `dateAfter`; register those constraints explicitly if needed.
- **`AddRule(name, predicate)`** — value-less rule; frontend sends `{ "<name>": { "value": null, "matchMode": "rule" } }`.
- **`AddRule<TValue>(name, predicate)`** — rule with a value (`TValue : new()`); `TValue` must have a **public parameterless constructor**. The frontend sends `{ "<name>": { "value": <TValue as JSON>, "matchMode": "rule" } }`. JSON property names on the value object are **case-insensitive** (`from` / `From`). Missing properties deserialize as **default** — document the full shape for agents. **Enum-typed properties on `TValue`** must be sent as JSON numbers (object deserialization uses `JsonSerializerDefaults.Web` without string-enum conversion).

Rule names are **case-sensitive** and are the contract with the frontend — keep the comment listing them up to date.

Unknown rule name, or **value/no-value mismatch** (value sent to a value-less rule or `null` sent to `AddRule<TValue>`) → `400` `validation.datatable.invalid-rule`. A registered rule whose value **cannot be converted** to the rule type → `400` `validation.datatable.invalid-filter-value`.

Before shipping a rule with an object value, verify it deserializes with the project’s JSON setup by sending the exact request body the frontend sends (for example `{ "first": 0, "rows": 10, "filters": { "priceBetween": { "value": { "from": 10, "to": 50 }, "matchMode": "rule" } } }`) to the GetAll endpoint in an integration test and asserting a 200 with the expected rows.

---

### 3. `IGlobalFilterExpression<TEntity, TKey>`

Since **10.2.0**, `globalFilter` on `PrimeTableMetaData` is applied via `IGlobalFilterExpression<TEntity, TKey>` for the service’s entity, resolved from the **entity’s assembly** (**one** implementation per entity; `TKey` matches the entity key, or use `IGlobalFilterExpression<TEntity>` when `TKey` is `int`):

```csharp
using System.Linq.Expressions;
using BaseCrud.Abstractions.Expressions;

public sealed class ProductGlobalFilter : IGlobalFilterExpression<Product, Guid>
{
    public Expression<Func<Product, bool>> GlobalSearchExpression(string strSearch)
        => p => p.Name.Contains(strSearch) || (p.Description != null && p.Description.Contains(strSearch));
}
```

Without an implementation, `globalFilter` is ignored. The class must be non-abstract with a public parameterless constructor (BaseCrud creates one shared instance per service type); without that constructor every request that sends `globalFilter` fails with `500`. A second implementation for the same entity is ignored.

---

### 4. Override public `virtual` methods

On `BaseCrudService`, public **virtual** entry points include all read methods listed in §1, plus `InsertAsync` and `UpdateAsync` overloads. **`PatchUpdateAsync` and `DeactivateByIdAsync` are not virtual** — add a new method or wrap instead (`DeactivateByIdAsync` still honors `customAction` on the base implementation).

Protected members you can compose:

`DbContext`, `Set`, `QueryableOfActive`, `QueryableOfUntrackedActive`, `MappingRegistry`, `ExpressionBuilder`, `HandleGetAllQueryAsync`, `GetQuery`, `RetrieveDataAsync`, `HandleGlobalFilter`, `HandleSelection`, `CheckInsertValidity`, `CheckUpdateValidityAsync`, `HandleSaveChangesAsync`, `HandleUpdateAsync`, `HandleInsertAsync`

Failure results from overrides (same helpers as the base class):

```csharp
return BadRequest(new ValidationServiceError("Price must be positive", "product.price-not-positive"));
return NotFound(new NotFoundServiceError());
```

Example — validate before insert:

```csharp
public override async Task<ServiceResult<ProductDetailsDto>> InsertAsync(
    ProductDetailsDto entity,
    IUserProfile<int>? userProfile,
    CancellationToken cancellationToken = default)
{
    if (entity.Price <= 0)
        return BadRequest(new ValidationServiceError(
            "Price must be positive",
            "product.price-not-positive"));

    return await base.InsertAsync(entity, userProfile, cancellationToken);
}
```

---

### 5. JSON Patch and bulk patch

`PatchUpdateAsync` overloads are **not `virtual`**. JSON `PatchUpdateAsync(id, JsonPatchDocument<TDtoFull>, user)` loads the entity, maps to the DTO, runs **`patch.ApplyTo`**, then calls **`UpdateAsync`**. That means:

- An **`UpdateAsync` override does not protect PATCH** — authorization, ownership, and business rules in that override run only **after** the patch document is applied. A failing **`test`** operation can still reveal current field values.
- Run the same **scope/ownership check before** calling `PatchUpdateAsync` — typically in the controller, Minimal API endpoint, or a dedicated wrapper method on your service (not by overriding `PatchUpdateAsync` on `BaseCrudService`):

```csharp
static ValueTask<IQueryable<Order>> OwnerScope(
    CrudActionContext<Order, Guid, int> ctx) =>
    ValueTask.FromResult(
        ctx.UserProfile?.UserName is { Length: > 0 } owner
            ? ctx.Queryable.Where(o => o.CreatedBy == owner)
            : ctx.Queryable.Where(o => false));

[HttpPatch("{id}")]
public async Task<IActionResult> Patch(
    Guid id,
    [FromBody] JsonPatchDocument<OrderDetailsDto> patch,
    CancellationToken ct)
{
    ServiceResult<Order?> scoped = await service.GetEntityByIdAsync(
        id, UserProfile, customAction: OwnerScope, cancellationToken: ct);

    scoped.TryGetResult(out Order? row);
    if (row is null)
        return NotFound();

    return (await service.PatchUpdateAsync(id, patch, UserProfile, ct)).ToActionResult();
}
```

Supported operations: `add`, `remove`, `replace`, `test`. `move` / `copy` and any op targeting `/id` are rejected → `validation.jsonPatch.unsupportedOperation`, `validation.jsonPatch.idImmutable`. Apply failures → `validation.jsonPatch.applyFailed`. After apply, the patched DTO flows through `UpdateMappingToEntity` and `UpdateAsync`.

**Setter-based** `PatchUpdateAsync` (`Action<UpdateSettersBuilder<TEntity>>`) uses EF `ExecuteUpdate` on the entity set. It does **not** run `UpdateMappingToEntity` or your `UpdateAsync` overrides (no DTO-level validation unless you wrap the call). Scope those the same way before calling.

```csharp
await service.PatchUpdateAsync(id, s => { s.SetProperty(p => p.Price, 10m); }, user);
```

**Bulk** `PatchUpdateAsync(predicate, setters => …)` runs against `DbSet<TEntity>` with **no** `Active == true` filter — deactivated rows can match unless the predicate excludes them. Also skips `UpdateMappingToEntity`. Signature (`IEfCrudService`):

`Task<ServiceResult<int>> PatchUpdateAsync(Expression<Func<TEntity, bool>> predicate, Action<UpdateSettersBuilder<TEntity>> setPropertyCalls, IUserProfile<TUserKey>? userProfile, CancellationToken cancellationToken = default)`

AND your owner predicate into the caller’s filter:

```csharp
string owner = userProfile!.UserName!;
return await service.PatchUpdateAsync(
    p => p.Active && p.CreatedBy == owner && p.CategoryId == categoryId,
    s => { s.SetProperty(p => p.Archived, true); },
    userProfile);
```

#### Guard non-virtual `PatchUpdateAsync` / `DeactivateByIdAsync` for interface callers

`PatchUpdateAsync` and `DeactivateByIdAsync` are **not `virtual`**, so overrides do not apply. Typical layout: `IProductService : IEfCrudService<Product, …>` and `class ProductService : BaseCrudService<Product, …>, IProductService`. Re-implement the interface members so **DI callers through `IProductService`** hit your guard; code that holds **`ProductService` directly** and calls `base` methods bypasses it.

```csharp
public sealed class ProductService(AppDbContext db, IDtoMappingRegistry registry)
    : BaseCrudService<Product, ProductDto, ProductDetailsDto, Guid, int>(db, registry),
      IProductService
{
    async Task<ServiceResult<ProductDetailsDto>> IEfCrudService<Product, ProductDto, ProductDetailsDto, Guid, int>.PatchUpdateAsync(
        Guid id,
        JsonPatchDocument<ProductDetailsDto> patch,
        IUserProfile<int>? userProfile,
        CancellationToken cancellationToken)
    {
        ServiceResult<Product?> scoped = await GetEntityByIdAsync(
            id, userProfile, customAction: ctx => ProductScope(ctx, null), cancellationToken);

        scoped.TryGetResult(out Product? row);
        if (row is null)
            return NotFound(new NotFoundServiceError());

        return await base.PatchUpdateAsync(id, patch, userProfile, cancellationToken);
    }

    async Task<ServiceResult> ICrudService<Product, ProductDto, ProductDetailsDto, Guid, int>.DeactivateByIdAsync(
        Guid id,
        IUserProfile<int>? userProfile,
        Func<CrudActionContext<Product, Guid, int>, ValueTask<IQueryable<Product>>>? customAction,
        CancellationToken cancellationToken)
        => await base.DeactivateByIdAsync(
            id,
            userProfile,
            customAction: ctx => ProductScope(ctx, callerAction: customAction),
            cancellationToken);

    // ProductScope(ctx, callerAction) from §1 …
}
```

(`public new Task<…> PatchUpdateAsync(…)` hides the base member for **concrete** `ProductService` references only; prefer **explicit interface implementation** so `IProductService` / `IEfCrudService` / `ICrudService` dispatch to the guarded body.)

Controllers need `AddNewtonsoftJson()` for `JsonPatchDocument` binding (see `references/setup.md`).

## Pitfalls

- Prefer `customAction` over overriding; prefer overriding a public `virtual` method over reimplementing query logic.
- Owner scoping hides legacy rows with a `null` owner column — backfill before enforcing scopes.
- `SelectExpression` / filter predicates must be EF-translatable.
- `UpdateMappingToEntity` must preserve `Id`, `Active`, audit fields, and DTO-unowned columns (see `references/add-crud-feature.md`).

## Verify

1. Custom rule appears in `GetAllAsync` with `{ "filters": { "myRule": { "matchMode": "rule", "value": null } } }`.
2. `globalFilter` narrows results after `IGlobalFilterExpression` is registered in the entity assembly.
3. `DeactivateByIdAsync` with `customAction` returns `404` for an id outside the scope and leaves the row active.
4. JSON Patch with `Content-Type: application/json-patch+json` updates only intended fields.