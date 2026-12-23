# Query BaseCrud read APIs

## When to use

- Expose or call a paged, filtered, sorted list (`PrimeTableMetaData` / lazy table).
- Choose among `GetAllAsync`, `GetListAsync`, `GetByIdAsync`, and related reads.
- Return a different registered DTO from a read (`TResult` overloads).

## Read methods

All methods live on `ICrudService<TEntity, TDto, TDtoFull, TKey, TUserKey>` (implemented by `BaseCrudService`). Reads accept optional `customAction` and `cancellationToken` — use **named arguments** when you omit `customAction`. `InsertAsync`, `UpdateAsync`, and `PatchUpdateAsync` do **not** take `customAction` (see `references/customizing.md`).

| Method | Returns | Use for |
|---|---|---|
| `GetAllAsync(meta, user)` | `ServiceResult<QueryResult<TDto>>` (`Items`, `TotalItems`) | paged/filtered/sorted tables |
| `GetAllAsync<TResult>(meta, user)` | `ServiceResult<QueryResult<TResult>>` | same, another registered DTO |
| `GetListAsync(user)` / `GetListAsync<TResult>(user)` | `ServiceResult<IAsyncEnumerable<…>>` | dropdowns, exports (no paging) |
| `GetFullEntityListAsync(user)` | `ServiceResult<IAsyncEnumerable<TDtoFull>>` | full list in details shape |
| `GetEntityListAsync(user)` | `ServiceResult<IAsyncEnumerable<TEntity>>` | internal use, untracked entities |
| `GetByIdAsync(id, user)` / `GetByIdAsync<TResult>(id, user)` | `ServiceResult<TDtoFull?>` / `<TResult?>` | details |
| `GetEntityByIdAsync(id, user)` | `ServiceResult<TEntity?>` | internal use |

On **`ICrudService`**, both `GetListAsync` overloads take a **non-nullable** `IUserProfile<TUserKey> userProfile` (unlike `GetAllAsync` and most other reads, which accept `IUserProfile<TUserKey>?`).

**Missing row:** `GetByIdAsync` → **`404`** `db.not-found-by-id`. `GetEntityByIdAsync` → **`204 No Content`** with a `null` entity (implicit conversion from `null`).

**Invalid `int` id:** `GetByIdAsync` / `GetEntityByIdAsync` with `int` id below `1` → **`400`** `validation.id.error` (default `IdValidationServiceError` key).

### `TResult` overloads

`TResult : class, IDataTransferObject<TEntity, TKey>` must have exactly one `IDtoMapping<TEntity, TResult, TKey>` in an assembly listed in `BaseCrudServiceOptions.Assemblies`. Otherwise `MappingRegistry.Get` throws `MissingDtoMappingException` at call time (the service’s default `TDto` / `TDtoFull` mappings are validated at startup).

## `PrimeTableMetaData` server-side behavior

Used by `GetAllAsync` (`BaseCrud.PrimeNg.PrimeTableMetaData` implements `IDataTableMetaData`):

- **`First`** must be ≥ 0; **`Rows`** must be ≥ 1 — otherwise `400` with `validation.datatable.first-number-below-one` / `validation.datatable.rows-number-below-one`.
- **Sort:** one field from `sortField`; `sortOrder == 1` is ascending, any other value is descending. Field names are matched case-insensitively to entity properties.
- **Order stability:** results are always ordered by entity `Id` last (tie-breaker after the caller’s sort).
- **Filters:** combined with **AND**. Filters whose value is `null` are **skipped** (cleared PrimeNG column filters). Field names are case-insensitive entity properties. Values are converted to the property type before compare.
- **Global search:** since **10.2.0**, `globalFilter` applies when the entity’s assembly defines `IGlobalFilterExpression<TEntity, TKey>` (one per entity).
- **Date match modes:** `dateIs`, `dateIsNot`, `dateBefore`, `dateAfter` compare **whole calendar days** (`dateIsNot` also matches rows with a `null` date). Legacy `is`, `isNot`, `before`, `after` compare exact date-time values.
- **Unknown match mode:** `400` with `validation.datatable.invalid-match-mode` through `GetAllAsync`. Direct `ExpressionBuilder.BuildFilterExpression` / `GetQuery` throws `InvalidFilterValueException`. `PrimeTableMetaData.FilterExpressionMetaData` skips unknown modes; check `UnknownMatchModeFilters` if you read metadata yourself.
- **Unknown rule** (`matchMode: "rule"`): `400` with `validation.datatable.invalid-rule` through `GetAllAsync`. Direct `ExpressionBuilder` rule APIs throw `InvalidOperationException`.
- **Active rows only:** queries start from `Active == true` (soft deactivate hides rows from reads).

The full wire contract, match modes, and rules are in `references/frontend.md`.

## Building `PrimeTableMetaData` in C# (tests, server-side calls)

```csharp
using BaseCrud.PrimeNg;
using BaseCrud.ServiceResults;

var meta = new PrimeTableMetaData
{
    First = 0,
    Rows = 20,
    SortField = "price",
    SortOrder = -1,
    Filters = new Dictionary<string, FilterMetadata>
    {
        ["name"] = new() { MatchMode = "contains", Value = "phone" }
    }
};

ServiceResult<QueryResult<ProductDto>> result = await service.GetAllAsync(meta, userProfile: null);
```

## Pitfalls

- Calling `GetQuery` / `ExpressionBuilder` yourself bypasses datatable validation → exceptions instead of `400`.
- `globalFilter` has no effect without `IGlobalFilterExpression` in the entity’s assembly (see `references/customizing.md`).
- Custom filters apply to **entity** properties only; computed or DTO-only fields need `AddRule` (see `references/customizing.md`).

## Verify

1. `POST …/query` (or `GetAllAsync` in a test) with `{ "first": 0, "rows": 10 }` → `200`, `items` and `totalItems`.
2. Unknown `sortField` / filter key → `400` and `validation.datatable.invalid-sort-field` or `validation.datatable.invalid-filter-field`.
3. `GET` by id with `GetEntityByIdAsync` and missing row → `204`; same id through `GetByIdAsync` → `404`.