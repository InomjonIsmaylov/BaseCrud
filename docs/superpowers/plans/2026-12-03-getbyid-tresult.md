# Registry-backed `TResult` Read Overloads Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add registry-backed `GetByIdAsync<TResult>`, `GetAllAsync<TResult>`, and `GetListAsync<TResult>` overloads so callers can project reads to any registered `IDataTransferObject` without changing existing non-generic APIs.

**Architecture:** Keep non-generic methods. Generalize `HandleSelection` / get-all helpers to `TResult`, then implement the three public overloads by resolving `MappingRegistry.Get<TEntity, TResult, TKey>()` and selecting. Missing mappings throw `MissingDtoMappingException` at call time (same as today).

**Tech Stack:** .NET 10, EF Core, `IDtoMappingRegistry`, `ICrudService` / `BaseCrudService`, Tester sample for verification.

**Spec:** `docs/superpowers/specs/2026-12-03-getbyid-tresult-design.md`

## Global Constraints

- Additive API only — do **not** remove or change existing non-generic `GetByIdAsync` / `GetAllAsync` / `GetListAsync` signatures
- `TResult` constraint: **`where TResult : class, IDataTransferObject<TEntity, TKey>`**
- Mapping source: **`MappingRegistry.Get<TEntity, TResult, TKey>()`** only (no caller-supplied expression projections)
- Do **not** make non-generic methods thin wrappers (keep them as independent public methods; helpers may be shared underneath)
- Do **not** change `GetEntityByIdAsync`, `GetEntityListAsync`, `GetFullEntityListAsync`, or write/update/patch APIs
- Do **not** extend startup mapping validation beyond the service’s `TDto` / `TDtoFull` pair
- **No** new unit-test project — verify with `dotnet build` + Tester sample calls
- After code changes: `graphify update .` from repo root if `graphify-out/graph.json` exists; never create `src/graphify-out`
- Always run graphify / build from **repo root** (`/home/user01/RiderProjects/BaseCrud`)

---

## File Structure

| File | Responsibility |
|---|---|
| `src/BaseCrud.EntityFrameworkCore/BaseCrudProtectedMethods.cs` | **Modify** — generic `HandleSelection` / `RetrieveDataAsync` / `HandleGetAllQueryAsync` |
| `src/BaseCrud.Abstractions/Services/ICrudService.cs` | **Modify** — declare three `TResult` overloads |
| `src/BaseCrud.EntityFrameworkCore/BaseCrudService.cs` | **Modify** — implement three `TResult` overloads |
| `src/Tester/Program.cs` | **Modify** — exercise `GetByIdAsync<ModelDto>`, `GetListAsync<ModelDetailsDto>`, `GetAllAsync<ModelDetailsDto>`, and missing-mapping path |
| `src/Tester/UnmappedDto.cs` | **Create** — DTO implementing `IDataTransferObject<Model>` with no `IDtoMapping` (for throw verification) |
| `docs/docs/getting-started.md` | **Modify** — short example of `GetByIdAsync<TDto>` |

`IEfCrudService` inherits `ICrudService` and does **not** re-declare these read methods — leave it unchanged.

---

### Task 1: Generic protected helpers

**Files:**
- Modify: `src/BaseCrud.EntityFrameworkCore/BaseCrudProtectedMethods.cs`

**Interfaces:**
- Consumes: `IDtoMappingRegistry.Get<TEntity, TDto, TKey>()`, existing `GetQuery` / `HandleGlobalFilter`
- Produces: `HandleSelection<TResult>`, `RetrieveDataAsync<TResult>`, `HandleGetAllQueryAsync<TResult>`; non-generic helpers forward to `TDto`

- [ ] **Step 1: Replace `HandleSelection` with generic + forwarder**

Replace the existing `HandleSelection` method with:

```csharp
protected IQueryable<TResult> HandleSelection<TResult>(IQueryable<TEntity> query)
    where TResult : class, IDataTransferObject<TEntity, TKey>
{
    var mapping = MappingRegistry.Get<TEntity, TResult, TKey>();
    return query.Select(mapping.SelectExpression);
}

protected IQueryable<TDto> HandleSelection(IQueryable<TEntity> query)
    => HandleSelection<TDto>(query);
```

- [ ] **Step 2: Generalize `RetrieveDataAsync`**

Replace the existing `RetrieveDataAsync` with:

```csharp
/// <exception cref="OperationCanceledException" />
protected Task<List<TResult>> RetrieveDataAsync<TResult>(
    IDataTableMetaData dataTableMeta,
    IQueryable<TEntity> query,
    CancellationToken cancellationToken
)
    where TResult : class, IDataTransferObject<TEntity, TKey>
{
    PaginationMetaData paginationMeta = dataTableMeta.PaginationMetaData;

    query = query
        .Skip(paginationMeta.First)
        .Take(paginationMeta.Rows);

    IQueryable<TResult> queryableOfSelected = HandleSelection<TResult>(query);

    return queryableOfSelected.ToListAsync(cancellationToken);
}

protected Task<List<TDto>> RetrieveDataAsync(
    IDataTableMetaData dataTableMeta,
    IQueryable<TEntity> query,
    CancellationToken cancellationToken
)
    => RetrieveDataAsync<TDto>(dataTableMeta, query, cancellationToken);
```

- [ ] **Step 3: Generalize `HandleGetAllQueryAsync`**

Replace the existing `HandleGetAllQueryAsync` body/signature with a generic method, and keep a non-generic forwarder:

```csharp
/// <exception cref="OperationCanceledException" />
protected async Task<ServiceResult<(int totalCount, IEnumerable<TResult> data)>> HandleGetAllQueryAsync<TResult>(
    IDataTableMetaData dataTableMeta,
    IUserProfile<TUserKey>? userProfile,
    CancellationToken cancellationToken,
    Func<CrudActionContext<TEntity, TKey, TUserKey>, ValueTask<IQueryable<TEntity>>>? customAction = null)
    where TResult : class, IDataTransferObject<TEntity, TKey>
{
    if (dataTableMeta.PaginationMetaData.Rows <= 0)
        return BadRequest(
            new DataTableValidationServiceError(
                "Rows must be greater than 0",
                ErrorKey: ErrorKeys.Validation.Datatable.RowsCountMustBeGreaterThanZero)
        );

    if (dataTableMeta.PaginationMetaData.First < 0)
        return BadRequest(
            new DataTableValidationServiceError(
                "First must be greater than or equal to 0",
                ErrorKey: ErrorKeys.Validation.Datatable.FirstMustBeGreaterThanOrEqualToZero)
        );

    IQueryable<TEntity> query = GetQuery(dataTableMeta);

    query = HandleGlobalFilter(dataTableMeta, query);

    if (customAction != null)
        query = await customAction(
            new CrudActionContext<TEntity, TKey, TUserKey>(
                query,
                userProfile,
                dataTableMeta,
                cancellationToken
            )
        );

    int totalCount = await query.CountAsync(cancellationToken);

    List<TResult> data = await RetrieveDataAsync<TResult>(dataTableMeta, query, cancellationToken);

    return (totalCount, data);
}

protected Task<ServiceResult<(int totalCount, IEnumerable<TDto> data)>> HandleGetAllQueryAsync(
    IDataTableMetaData dataTableMeta,
    IUserProfile<TUserKey>? userProfile,
    CancellationToken cancellationToken,
    Func<CrudActionContext<TEntity, TKey, TUserKey>, ValueTask<IQueryable<TEntity>>>? customAction = null)
    => HandleGetAllQueryAsync<TDto>(dataTableMeta, userProfile, cancellationToken, customAction);
```

- [ ] **Step 4: Build**

Run from repo root:

```bash
dotnet build src/BaseCrud.EntityFrameworkCore/BaseCrud.EntityFrameworkCore.csproj
```

Expected: PASS

- [ ] **Step 5: Commit**

```bash
git add src/BaseCrud.EntityFrameworkCore/BaseCrudProtectedMethods.cs
git commit -m "$(cat <<'EOF'
Refactor CRUD read helpers to support generic TResult projections.

EOF
)"
```

---

### Task 2: Interface + `GetByIdAsync<TResult>` / `GetListAsync<TResult>` / `GetAllAsync<TResult>`

**Files:**
- Modify: `src/BaseCrud.Abstractions/Services/ICrudService.cs`
- Modify: `src/BaseCrud.EntityFrameworkCore/BaseCrudService.cs`

**Interfaces:**
- Consumes: `HandleSelection<TResult>`, `HandleGetAllQueryAsync<TResult>` from Task 1; `MappingRegistry.Get`
- Produces: three public overloads on `ICrudService` / `BaseCrudService`

- [ ] **Step 1: Add interface members**

In `src/BaseCrud.Abstractions/Services/ICrudService.cs`, after the existing `GetByIdAsync` method (after its closing `;`), add:

```csharp
    /// <summary>
    ///     Gets the first entity by executing query to database table and maps to <typeparamref name="TResult" />
    /// </summary>
    /// <typeparam name="TResult">Registered DTO type that maps the entity</typeparam>
    /// <param name="id">PK of the Entity</param>
    /// <param name="userProfile"><see cref="IUserProfile{TUserKey}" /> value or <see langword="null"/> when user is unauthorized</param>
    /// <param name="customAction">Additional custom action to perform over query</param>
    /// <param name="cancellationToken">Token to cancel long execution</param>
    /// <returns>
    ///     The first entity mapped as <typeparamref name="TResult" /> or <see langword="null" /> taken by executing query to
    ///     database table, wrapped with <see cref="ServiceResult{T}"/>
    /// </returns>
    /// <exception cref="OperationCanceledException" />
    Task<ServiceResult<TResult?>> GetByIdAsync<TResult>(
        TKey id,
        IUserProfile<TUserKey>? userProfile,
        Func<CrudActionContext<TEntity, TKey, TUserKey>, ValueTask<IQueryable<TEntity>>>? customAction = null,
        CancellationToken cancellationToken = default)
        where TResult : class, IDataTransferObject<TEntity, TKey>;
```

After the existing `GetAllAsync` method, add:

```csharp
    /// <summary>
    ///     Gets all entities by executing query to database table and maps entities to <typeparamref name="TResult" />
    /// </summary>
    /// <typeparam name="TResult">Registered DTO type that maps the entity</typeparam>
    /// <param name="dataTableMeta">Meta data as <see cref="IDataTableMetaData" /></param>
    /// <param name="userProfile"><see cref="IUserProfile{TUserKey}" /> value or <see langword="null"/> when user is unauthorized</param>
    /// <param name="customAction">Additional custom action to perform over query</param>
    /// <param name="cancellationToken">Token to cancel long execution</param>
    /// <returns>
    ///     <see cref="QueryResult{TResult}" /> of entities, wrapped with <see cref="ServiceResult{T}"/>
    /// </returns>
    /// <exception cref="OperationCanceledException" />
    Task<ServiceResult<QueryResult<TResult>>> GetAllAsync<TResult>(
        IDataTableMetaData dataTableMeta,
        IUserProfile<TUserKey>? userProfile,
        Func<CrudActionContext<TEntity, TKey, TUserKey>, ValueTask<IQueryable<TEntity>>>? customAction = null,
        CancellationToken cancellationToken = default)
        where TResult : class, IDataTransferObject<TEntity, TKey>;
```

After the existing `GetListAsync` method, add:

```csharp
    /// <summary>
    ///     Gets the <see cref="IAsyncEnumerable{TResult}" /> of <typeparamref name="TResult"/> by executing query to database table
    /// </summary>
    /// <typeparam name="TResult">Registered DTO type that maps the entity</typeparam>
    /// <param name="userProfile"><see cref="IUserProfile{TUserKey}" /> value or <see langword="null"/> when user is unauthorized</param>
    /// <param name="customAction">Additional custom action to perform over query</param>
    /// <param name="cancellationToken">Token to cancel long execution</param>
    /// <returns>
    ///     <see cref="IAsyncEnumerable{TResult}" />, wrapped with <see cref="ServiceResult{T}"/>
    /// </returns>
    /// <exception cref="OperationCanceledException" />
    Task<ServiceResult<IAsyncEnumerable<TResult>>> GetListAsync<TResult>(
        IUserProfile<TUserKey> userProfile,
        Func<CrudActionContext<TEntity, TKey, TUserKey>, ValueTask<IQueryable<TEntity>>>? customAction = null,
        CancellationToken cancellationToken = default)
        where TResult : class, IDataTransferObject<TEntity, TKey>;
```

Match nullability of `userProfile` to each existing sibling method (`GetListAsync` keeps non-nullable `IUserProfile<TUserKey>`).

- [ ] **Step 2: Implement `GetByIdAsync<TResult>` in `BaseCrudService`**

Place immediately after the existing non-generic `GetByIdAsync` method:

```csharp
    public virtual async Task<ServiceResult<TResult?>> GetByIdAsync<TResult>(
        TKey id,
        IUserProfile<TUserKey>? userProfile,
        Func<CrudActionContext<TEntity, TKey, TUserKey>, ValueTask<IQueryable<TEntity>>>? customAction = null,
        CancellationToken cancellationToken = default)
        where TResult : class, IDataTransferObject<TEntity, TKey>
    {
        if (id is int intId and < 1)
            return BadRequest(new IdValidationServiceError("Id " + intId + "must be greater than zero"));

        IQueryable<TEntity> query = QueryableOfUntrackedActive.Where(x => x.Id.Equals(id));

        if (customAction != null)
            query = await customAction(
                new CrudActionContext<TEntity, TKey, TUserKey>(
                    query,
                    userProfile,
                    DataTableMetaData: null,
                    cancellationToken
                )
            );

        var mapping = MappingRegistry.Get<TEntity, TResult, TKey>();

        TResult? result = await query
            .Select(mapping.SelectExpression)
            .FirstOrDefaultAsync(cancellationToken);

        if (result is null)
            return NotFound(new NotFoundServiceError());

        return result;
    }
```

- [ ] **Step 3: Implement `GetListAsync<TResult>`**

Place immediately after the existing non-generic `GetListAsync` method:

```csharp
    public virtual async Task<ServiceResult<IAsyncEnumerable<TResult>>> GetListAsync<TResult>(
        IUserProfile<TUserKey> userProfile,
        Func<CrudActionContext<TEntity, TKey, TUserKey>, ValueTask<IQueryable<TEntity>>>? customAction = null,
        CancellationToken cancellationToken = default)
        where TResult : class, IDataTransferObject<TEntity, TKey>
    {
        IQueryable<TEntity> query = QueryableOfUntrackedActive;

        if (customAction != null)
            query = await customAction(
                new CrudActionContext<TEntity, TKey, TUserKey>(
                    query,
                    userProfile,
                    DataTableMetaData: null,
                    cancellationToken
                )
            );

        IQueryable<TResult> queryableOfSelected = HandleSelection<TResult>(query);

        return Ok(queryableOfSelected.AsAsyncEnumerable());
    }
```

- [ ] **Step 4: Implement `GetAllAsync<TResult>`**

Place immediately after the existing non-generic `GetAllAsync` method:

```csharp
    public virtual async Task<ServiceResult<QueryResult<TResult>>> GetAllAsync<TResult>(
        IDataTableMetaData dataTableMeta,
        IUserProfile<TUserKey>? userProfile,
        Func<CrudActionContext<TEntity, TKey, TUserKey>, ValueTask<IQueryable<TEntity>>>? customAction = null,
        CancellationToken cancellationToken = default)
        where TResult : class, IDataTransferObject<TEntity, TKey>
    {
        ServiceResult<(int totalCount, IEnumerable<TResult> data)> queryResult =
            await HandleGetAllQueryAsync<TResult>(dataTableMeta, userProfile, cancellationToken, customAction);

        if (!queryResult.IsSuccess)
            return ServiceResult.FromFailed(queryResult).ToType<QueryResult<TResult>>();

        (int totalCount, IEnumerable<TResult> data) = queryResult.Result;

        var result = new QueryResult<TResult>
        {
            TotalItems = totalCount,
            Items = data
        };

        return result;
    }
```

- [ ] **Step 5: Build Abstractions + EntityFrameworkCore + Tester**

```bash
dotnet build src/BaseCrud.Abstractions/BaseCrud.Abstractions.csproj
dotnet build src/BaseCrud.EntityFrameworkCore/BaseCrud.EntityFrameworkCore.csproj
dotnet build src/Tester/Tester.csproj
```

Expected: PASS

- [ ] **Step 6: Commit**

```bash
git add src/BaseCrud.Abstractions/Services/ICrudService.cs \
        src/BaseCrud.EntityFrameworkCore/BaseCrudService.cs
git commit -m "$(cat <<'EOF'
Add registry-backed GetById/GetAll/GetList TResult overloads.

EOF
)"
```

---

### Task 3: Tester verification (success + missing mapping)

**Files:**
- Create: `src/Tester/UnmappedDto.cs`
- Modify: `src/Tester/Program.cs`

**Interfaces:**
- Consumes: `GetByIdAsync<TResult>`, `GetListAsync<TResult>`, `GetAllAsync<TResult>` from Task 2
- Produces: sample calls proving list DTO by id, details DTO via GetAll/GetList, and `MissingDtoMappingException` for unmapped DTO

- [ ] **Step 1: Add unmapped DTO**

Create `src/Tester/UnmappedDto.cs`:

```csharp
using BaseCrud.Entities;

namespace Tester;

/// <summary>
/// Intentionally has no <c>IDtoMapping&lt;Model, UnmappedDto&gt;</c> so registry lookups fail.
/// </summary>
public sealed class UnmappedDto : IDataTransferObject<Model>
{
    public int Id { get; set; }
    public string? Name { get; set; }
}
```

- [ ] **Step 2: Exercise success paths in `Program.cs`**

After the existing `ControllerGetByIdAsync(service, b, user, logger);` call inside `Main`/`Run` flow, add:

```csharp
        await ControllerGetByIdAsListDtoAsync(service, b, user, logger);
        await ControllerGetListAsDetailsAsync(service, user, logger);
        await ControllerGetAllAsDetailsAsync(service, metaData, user, logger);
        await ControllerGetByIdUnmappedThrowsAsync(service, b, user, logger);
```

Add these helpers near the existing controller helpers (same file):

```csharp
static async Task ControllerGetByIdAsListDtoAsync(
    IService service, ModelDetailsDto modelDetailsDto, UserProfile user, ILogger<IService> logger1)
{
    ServiceResult<ModelDto?> result = await service.GetByIdAsync<ModelDto>(modelDetailsDto.Id, user);

    if (result.TryGetResult(out ModelDto? dto))
        logger1.LogInformation("GetByIdAsync<ModelDto> => {dto}", dto?.ToString());
    else
        Console.WriteLine(result.Errors);
}

static async Task ControllerGetListAsDetailsAsync(
    IService service, UserProfile user, ILogger<IService> logger1)
{
    ServiceResult<IAsyncEnumerable<ModelDetailsDto>> result =
        await service.GetListAsync<ModelDetailsDto>(user);

    if (!result.TryGetResult(out IAsyncEnumerable<ModelDetailsDto>? stream) || stream is null)
    {
        Console.WriteLine(result.Errors);
        return;
    }

    await foreach (ModelDetailsDto item in stream)
        logger1.LogInformation("GetListAsync<ModelDetailsDto> item => {item}", item.ToString());
}

static async Task ControllerGetAllAsDetailsAsync(
    IService service, IDataTableMetaData metaData, UserProfile user, ILogger<IService> logger1)
{
    ServiceResult<QueryResult<ModelDetailsDto>> result =
        await service.GetAllAsync<ModelDetailsDto>(metaData, user);

    if (!result.TryGetResult(out QueryResult<ModelDetailsDto>? page) || page is null)
    {
        Console.WriteLine(result.Errors);
        return;
    }

    logger1.LogInformation(
        "GetAllAsync<ModelDetailsDto> total={total} count={count}",
        page.TotalItems,
        page.Items.Count());
}

static async Task ControllerGetByIdUnmappedThrowsAsync(
    IService service, ModelDetailsDto modelDetailsDto, UserProfile user, ILogger<IService> logger1)
{
    try
    {
        _ = await service.GetByIdAsync<UnmappedDto>(modelDetailsDto.Id, user);
        Console.WriteLine("ERROR: expected MissingDtoMappingException was not thrown");
    }
    catch (MissingDtoMappingException ex)
    {
        logger1.LogInformation("Missing mapping verified: {message}", ex.Message);
    }
}
```

Add usings at top of `Program.cs` if missing:

```csharp
using BaseCrud.Abstractions.Mapping;
using BaseCrud.Abstractions.Entities;
```

(`QueryResult<>`, `ServiceResult<>`, `IAsyncEnumerable<>` should already resolve via existing usings / global usings — add whatever the compiler reports.)

- [ ] **Step 3: Build Tester**

```bash
dotnet build src/Tester/Tester.csproj
```

Expected: PASS

- [ ] **Step 4: Run Tester (optional if DB available)**

```bash
dotnet run --project src/Tester/Tester.csproj
```

Expected: logs for `GetByIdAsync<ModelDto>`, list/all details paths, and `Missing mapping verified: ...`. If the DB is unavailable, build PASS is enough for this task; note the run failure in the commit message body only if you skip run.

- [ ] **Step 5: Commit**

```bash
git add src/Tester/UnmappedDto.cs src/Tester/Program.cs
git commit -m "$(cat <<'EOF'
Exercise TResult read overloads in Tester, including missing mapping.

EOF
)"
```

---

### Task 4: Docs + graphify

**Files:**
- Modify: `docs/docs/getting-started.md`
- Update: `graphify-out/` via `graphify update .`

**Interfaces:**
- Consumes: public API from Task 2
- Produces: documented example of alternate DTO by id

- [ ] **Step 1: Document the overload**

In `docs/docs/getting-started.md`, near the existing `GetAllAsync` controller example (around the weather GetAll section), add a short subsection:

```markdown
### Get by id as a different registered DTO

`GetByIdAsync` returns the details DTO by default. To project a registered list (or other) DTO instead:

```csharp
ServiceResult<WeatherForecastDto?> result =
    await service.GetByIdAsync<WeatherForecastDto>(id, UserProfile);
```

The same pattern applies to `GetAllAsync<TResult>` and `GetListAsync<TResult>`. The DTO must have an `IDtoMapping` registered; otherwise `MissingDtoMappingException` is thrown at call time.
```

Adjust the surrounding heading level so it matches neighboring sections (do not break the doc TOC structure).

- [ ] **Step 2: Update knowledge graph**

```bash
graphify update .
```

Expected: completes without writing `src/graphify-out`

- [ ] **Step 3: Final build**

```bash
dotnet build src/BaseCrud.EntityFrameworkCore/BaseCrud.EntityFrameworkCore.csproj
dotnet build src/Tester/Tester.csproj
dotnet build src/WebTester/WebTester.csproj
```

Expected: PASS

- [ ] **Step 4: Commit**

```bash
git add docs/docs/getting-started.md graphify-out
git commit -m "$(cat <<'EOF'
Document TResult read overloads and refresh graphify output.

EOF
)"
```

---

## Spec coverage checklist

| Spec requirement | Task |
|---|---|
| `GetByIdAsync<TResult>` | 2 |
| `GetAllAsync<TResult>` | 2 |
| `GetListAsync<TResult>` | 2 |
| `TResult : class, IDataTransferObject<...>` | 2 |
| Shared helpers (`HandleSelection` / get-all) | 1 |
| Non-generic methods unchanged / not thin wrappers | 1–2 |
| Missing mapping → `MissingDtoMappingException` | 3 |
| Success with alternate registered DTO | 3 |
| No startup validation expansion | (explicit non-change) |
| Docs example | 4 |
