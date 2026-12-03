# Registry-backed `TResult` read overloads — Design Spec

**Date:** 2026-12-03  
**Status:** Approved for implementation planning  
**Impact:** Additive API on `ICrudService` / `BaseCrudService`; small helper refactor in `BaseCrudProtectedMethods`

## Problem

Read APIs are fixed to the service’s primary DTO pair:

- `GetByIdAsync` → `TDtoFull`
- `GetAllAsync` / `GetListAsync` → `TDto`
- `GetFullEntityListAsync` → `TDtoFull`

`IDtoMappingRegistry` already supports any registered `IDtoMapping<TEntity, TDto>`, including third DTOs, but callers cannot project by id or list through an arbitrary registered DTO without hand-rolling queries.

## Goals

- Add generic read overloads that project via `MappingRegistry.Get<TEntity, TResult, TKey>()`
- Constrain `TResult` to `class, IDataTransferObject<TEntity, TKey>`
- Cover `GetByIdAsync`, `GetAllAsync`, and `GetListAsync` in one change
- Keep all existing non-generic methods and signatures unchanged (no breaking change)
- Reuse shared protected helpers so generic and non-generic paths do not drift

## Non-goals

- Caller-supplied `Expression<Func<TEntity, TResult>>` projections
- Making non-generic methods thin wrappers over the generic overloads
- Extending startup mapping validation beyond the service’s `TDto` / `TDtoFull` pair
- Changing `GetEntityByIdAsync`, `GetEntityListAsync`, or write/update/patch APIs
- Removing `GetFullEntityListAsync` (it remains the dedicated `TDtoFull` list helper)

## Approach

**Public generic overloads + shared protected helpers (chosen).**

1. Declare `GetByIdAsync<TResult>`, `GetAllAsync<TResult>`, and `GetListAsync<TResult>` on `ICrudService`
2. Implement on `BaseCrudService` (and re-declare on `IEfCrudService` only if that interface already mirrors the read surface)
3. Generalize selection / get-all helpers to `TResult`; keep existing `TDto`-typed helpers as thin forwards

Rejected alternatives:

- Copy-paste overload bodies (duplicates GetAll pipeline; drifts easily)
- Extension methods on `ICrudService` (poor discoverability; hard to override; awkward registry access)

## Architecture

```
GetByIdAsync<TResult>(id, …)
  → id validation (same as GetByIdAsync)
  → QueryableOfUntrackedActive.Where(Id == id)
  → optional customAction
  → MappingRegistry.Get<TEntity, TResult, TKey>()
  → Select → FirstOrDefault
  → NotFound if null, else Ok(result)

GetListAsync<TResult>(…)
  → QueryableOfUntrackedActive
  → optional customAction
  → HandleSelection<TResult>
  → AsAsyncEnumerable → Ok

GetAllAsync<TResult>(dataTableMeta, …)
  → HandleGetAllQueryAsync<TResult> (validate → filter/sort → customAction → count → page → select)
  → QueryResult<TResult> → Ok
```

Missing registry mapping throws `MissingDtoMappingException` at call time (same as existing mapped reads).

## Components

### API

On `ICrudService<TEntity, TDto, TDtoFull, TKey, TUserKey>`:

```csharp
Task<ServiceResult<TResult?>> GetByIdAsync<TResult>(
    TKey id,
    IUserProfile<TUserKey>? userProfile,
    Func<CrudActionContext<TEntity, TKey, TUserKey>, ValueTask<IQueryable<TEntity>>>? customAction = null,
    CancellationToken cancellationToken = default)
    where TResult : class, IDataTransferObject<TEntity, TKey>;

Task<ServiceResult<QueryResult<TResult>>> GetAllAsync<TResult>(
    IDataTableMetaData dataTableMeta,
    IUserProfile<TUserKey>? userProfile,
    Func<CrudActionContext<TEntity, TKey, TUserKey>, ValueTask<IQueryable<TEntity>>>? customAction = null,
    CancellationToken cancellationToken = default)
    where TResult : class, IDataTransferObject<TEntity, TKey>;

Task<ServiceResult<IAsyncEnumerable<TResult>>> GetListAsync<TResult>(
    IUserProfile<TUserKey>? userProfile,
    Func<CrudActionContext<TEntity, TKey, TUserKey>, ValueTask<IQueryable<TEntity>>>? customAction = null,
    CancellationToken cancellationToken = default)
    where TResult : class, IDataTransferObject<TEntity, TKey>;
```

Existing non-generic methods remain public and independently callable.

### Helpers

On `BaseCrudService` protected surface:

- Add `HandleSelection<TResult>(IQueryable<TEntity> query)`
- Keep `HandleSelection(...)` as a forward to `HandleSelection<TDto>(...)`
- Add `HandleGetAllQueryAsync<TResult>(...)` and `RetrieveDataAsync<TResult>(...)`
- Non-generic `GetAllAsync` continues to use the `TDto` path (directly or via the generic helpers instantiated with `TDto`)

### Behavior parity

| Concern | Rule |
|--------|------|
| Id validation on GetById | Same as current (`BadRequest` for invalid int id, etc.) |
| Missing entity on GetById | `NotFound` + `NotFoundServiceError` |
| Datatable validation on GetAll | Same as current (`Rows` / `First` checks) |
| Extra DTO types | Must have `IDtoMapping` registered; not required at startup unless they are the service’s `TDto` / `TDtoFull` |

## Testing

- `GetByIdAsync<TDto>` and `GetByIdAsync<TDtoFull>` succeed when mappings exist
- `GetListAsync<TResult>` / `GetAllAsync<TResult>` with a non-default registered DTO (third DTO if tester already has one; otherwise use the alternate of the pair)
- Unregistered `TResult` → `MissingDtoMappingException`
- Regression: existing non-generic GetById / GetAll / GetList behavior unchanged

## Compatibility

Additive API only. No signature removals or renames. Callers of `GetFullEntityListAsync` are unaffected; they may optionally migrate to `GetListAsync<TDtoFull>` later, but that is not required.
