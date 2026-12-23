# Customize BaseCrud services

## When to use

- Restrict rows (tenant, owner), add filters or global search, change insert/update/patch behavior, or partial updates.

## Decision ladder (cheapest first)

1. **`customAction`** — per-call query scoping on any read (and `DeactivateByIdAsync`).
2. **`IFilterExpression<TEntity>`** — custom property match modes and named rules for the data table.
3. **`IGlobalFilterExpression<TEntity, TKey>`** — wire up `globalFilter`.
4. **Override a public `virtual` method** on `BaseCrudService` — when every call needs the same behavior.
5. **Wrap or add methods** — for `PatchUpdateAsync` and `DeactivateByIdAsync` (not `virtual`).

---

### 1. `customAction`

Runs after filters/global search and before count/paging:

```csharp
ServiceResult<QueryResult<OrderDto>> result = await service.GetAllAsync(
    meta,
    user,
    customAction: ctx => ValueTask.FromResult(
        ctx.Queryable.Where(o => o.CreatedBy == ctx.UserProfile!.UserName)));
```

`CrudActionContext<TEntity, TKey, TUserKey>` exposes:

- `Queryable`
- `UserProfile`
- `DataTableMetaData`
- `CancellationToken`

Available on every read method and `DeactivateByIdAsync`.

**Every query of this service:** override a public `virtual` read and pass a fixed `customAction` to `base`:

```csharp
// ProductService : BaseCrudService<Product, ProductDto, ProductDetailsDto, Guid, int>
public override Task<ServiceResult<QueryResult<ProductDto>>> GetAllAsync(
    IDataTableMetaData meta,
    IUserProfile<int>? user,
    Func<CrudActionContext<Product, Guid, int>, ValueTask<IQueryable<Product>>>? customAction = null,
    CancellationToken cancellationToken = default)
    => base.GetAllAsync(
        meta,
        user,
        ctx => ValueTask.FromResult(
            ctx.Queryable.Where(p => p.TenantId == user!.TenantId)),
        cancellationToken);
```

---

### 2. `IFilterExpression<TEntity>`

`TEntity` needs a parameterless constructor; the filter class needs one too. Discovered from `BaseCrudServiceOptions.Assemblies`. **One** `IFilterExpression<TEntity>` per entity (two implementations → `InvalidOperationException` at startup).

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

public sealed class PriceRange
{
    public decimal From { get; set; }
    public decimal To { get; set; }
}
```

- **`ForProperty`** — replaces the default comparison for one property + `ExpressionConstraintsEnum` (e.g. `Equals`, `DateIs`). Custom filters registered only for `Equals` do **not** apply to `dateIs` / `dateIsNot` / `dateBefore` / `dateAfter`; register those constraints explicitly if needed.
- **`AddRule(name, predicate)`** — value-less rule; frontend sends `{ "<name>": { "value": null, "matchMode": "rule" } }`.
- **`AddRule<TValue>(name, predicate)`** — rule with a value (`TValue : new()`); frontend sends `{ "<name>": { "value": <TValue as JSON>, "matchMode": "rule" } }`.

Rule names are **case-sensitive** and are the contract with the frontend — keep the comment listing them up to date.

Unknown rule → `400` `validation.datatable.invalid-rule`. Unconvertible rule value or wrong value/no-value shape → `400` `validation.datatable.invalid-filter-value`.

Before shipping a rule with an object value, verify it deserializes with the project’s JSON setup by calling `GetAllAsync` in a test.

---

### 3. `IGlobalFilterExpression<TEntity, TKey>`

Must live in the **entity’s** assembly; the first implementation found is used:

```csharp
using BaseCrud.Abstractions.Expressions;

public sealed class ProductGlobalFilter : IGlobalFilterExpression<Product, Guid>
{
    public Expression<Func<Product, bool>> GlobalSearchExpression(string strSearch)
        => p => p.Name.Contains(strSearch) || (p.Description != null && p.Description.Contains(strSearch));
}
```

Without it, `globalFilter` in `PrimeTableMetaData` is ignored.

---

### 4. Override public `virtual` methods

On `BaseCrudService`, public **virtual** entry points include all `GetAllAsync`, `GetListAsync`, `GetByIdAsync`, `InsertAsync`, and `UpdateAsync` overloads. **`PatchUpdateAsync` and `DeactivateByIdAsync` are not virtual** — add a new method or wrap instead.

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

`PatchUpdateAsync(id, JsonPatchDocument<TDtoFull>, user)` (on `IEfCrudService` / `BaseCrudService`):

- Supported operations: `add`, `remove`, `replace`, `test`.
- `move` / `copy` and any op targeting `/id` are rejected → `validation.jsonPatch.unsupportedOperation`, `validation.jsonPatch.idImmutable`.
- Apply failures → `validation.jsonPatch.applyFailed`.
- Patch applies to the DTO, then flows through `UpdateMappingToEntity` and `UpdateAsync`.

Also available:

- `PatchUpdateAsync(id, setters => setters.SetProperty(p => p.Price, 10m), user)` — EF `ExecuteUpdate` on the entity.
- `PatchUpdateAsync(predicate, setters => …, user)` — bulk update by predicate (`ServiceResult<int>` rows affected).

Controllers need `AddNewtonsoftJson()` for `JsonPatchDocument` binding (see `references/setup.md`).

## Pitfalls

- Prefer `customAction` over overriding; prefer overriding a public `virtual` method over reimplementing query logic.
- `SelectExpression` / filter predicates must be EF-translatable.
- `UpdateMappingToEntity` must preserve `Id`, `Active`, audit fields, and DTO-unowned columns (see `references/add-crud-feature.md`).

## Verify

1. Custom rule appears in `GetAllAsync` with `{ "filters": { "myRule": { "matchMode": "rule", "value": null } } }`.
2. `globalFilter` narrows results after `IGlobalFilterExpression` is registered.
3. JSON Patch with `Content-Type: application/json-patch+json` updates only intended fields.