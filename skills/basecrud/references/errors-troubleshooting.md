# BaseCrud errors and troubleshooting

## When to use

- Map `ServiceResult` to HTTP responses.
- Interpret `errorKey` values for logging or i18n.
- Diagnose startup failures, EF translation errors, and datatable `400` responses.

## `ServiceResult` API

Non-generic `ServiceResult` and `ServiceResult<T>` share:

| Member | Meaning |
|---|---|
| `IsSuccess` | `true` when `StatusCode` is 2xx |
| `StatusCode` | HTTP-style status (200, 400, 404, …) |
| `Errors` | `IEnumerable<ServiceError>` when failed |

`ServiceResult<T>` also exposes:

- `Result` — payload on success.
- `TryGetResult(out T?)` — `true` when `IsSuccess`; sets `result` from `Result`.
- Implicit conversion **from** `T?` — value maps to `200 OK`; **`null` → `204 No Content`**.
- Implicit conversion between `ServiceResult` ↔ `ServiceResult<T>` for propagating failures.

`ServiceResult.Match(onSuccess, onFail)` (non-generic) branches on `IsSuccess`.

### Error types

All derive from `ServiceError(ErrorMessage, ErrorKey, Description?)`:

- `ValidationServiceError` — generic validation (`validation.error` default).
- `DataTableValidationServiceError` — datatable metadata (`validation.datatable.error` default).
- `IdValidationServiceError` — id guards (`validation.id.error` default).
- `NotFoundServiceError` — missing row (`db.not-found-by-id` default).
- `DatabaseUpdateError` / `DatabaseInsertError` — persistence failures (`db.update-error` / `db.insert-error` **defaults on the type**; see table below for what BaseCrud actually returns).

## HTTP mapping

Copy `templates/ServiceResultHttpExtensions.cs.txt` once per project. Failed responses serialize **`Errors` as a JSON array** of `ServiceError` objects (`errorMessage`, `errorKey`, optional `description`).

```csharp
using BaseCrud.ServiceResults;
using Microsoft.AspNetCore.Mvc;

namespace {{Namespace}};

public static class ServiceResultHttpExtensions
{
    public static IActionResult ToActionResult<T>(this ServiceResult<T> result)
    {
        if (!result.TryGetResult(out T? value))
            return new ObjectResult(result.Errors) { StatusCode = result.StatusCode };

        return value is null
            ? new NoContentResult()
            : new ObjectResult(value) { StatusCode = result.StatusCode };
    }

    public static IActionResult ToActionResult(this ServiceResult result)
        => result.IsSuccess
            ? new StatusCodeResult(result.StatusCode)
            : new ObjectResult(result.Errors) { StatusCode = result.StatusCode };

    public static IResult ToHttpResult<T>(this ServiceResult<T> result)
    {
        if (!result.TryGetResult(out T? value))
            return Results.Json(result.Errors, statusCode: result.StatusCode);

        return value is null
            ? Results.NoContent()
            : Results.Json(value, statusCode: result.StatusCode);
    }

    public static IResult ToHttpResult(this ServiceResult result)
        => result.IsSuccess
            ? Results.StatusCode(result.StatusCode)
            : Results.Json(result.Errors, statusCode: result.StatusCode);
}
```

Use `ToActionResult` in controllers and `ToHttpResult` in Minimal APIs (see `references/add-crud-feature.md`).

Protected helpers on `BaseCrudService` (`Ok`, `BadRequest`, `NotFound`, `InternalServerError`, …) build the same `ServiceResult` shapes.

## Error keys

Keys are defined under `BaseCrud.Errors.Keys.ErrorKeys`. Status codes below match `BaseCrudService` protected helpers and public methods verified in source (see `BaseCrudProtectedMethods.cs` partial).

| Key | Status | Cause | Fix |
|---|---|---|---|
| `db.not-found-by-id` | 404 | no active row with that id (or id outside `customAction` scope on `DeactivateByIdAsync` since 10.2.0) | check id / scope / row was deactivated |
| `db.is-deactivated` | 400 | updating a deactivated row | reactivate or reject in UI |
| `db.update-error` | 500 | setter `PatchUpdateAsync` when `ExecuteUpdate` affects 0 rows (`DatabaseUpdateError` default key) | inspect logs / entity state |
| `no-entities-to-change` | 400 | insert/update `SaveChanges` affected 0 rows (`DatabaseInsertError` / `DatabaseUpdateError` with this key) | check entity state / concurrency |
| `validation.error` | 400 | generic validation | read `errorMessage` |
| `validation.id.error` | 400 | `GetByIdAsync` / `GetEntityByIdAsync` with `int` id below `1` | send id ≥ 1 |
| `validation.id.empty-guid` | 400 | **insert** with `Guid` other than `Guid.Empty` | omit id or send `00000000-0000-0000-0000-000000000000` |
| `validation.id.not-zero` | 400 | **insert** with non-zero `int` id | send `0` on insert |
| `validation.id.invalid-id-should-be-default` | 400 | **insert** with non-default id for other key types | send `default(TKey)` |
| `validation.id.is-zero` | 400 | **update** with `int` id `0` | send real id |
| `validation.id.invalid-id-should-not-be-default` | 400 | **update** with `default(TKey)` (e.g. `Guid.Empty`) | send real id |
| `validation.datatable.rows-number-below-one` | 400 | `rows < 1` | send `rows ≥ 1` |
| `validation.datatable.first-number-below-one` | 400 | `first < 0` | send `first ≥ 0` |
| `validation.datatable.invalid-sort-field` | 400 | sort field is neither an entity property nor a queryable DTO field | fix name |
| `validation.datatable.invalid-filter-field` | 400 | filter key is neither an entity property nor a queryable DTO field | fix name or use a rule |
| `validation.datatable.invalid-filter-value` | 400 | value not convertible / mode not applicable to type / rule value bad type | fix value or mode |
| `validation.datatable.invalid-match-mode` | 400 | unknown match mode | use a listed mode (see `frontend.md`) |
| `validation.datatable.invalid-rule` | 400 | unknown rule, or value/no-value mismatch with `AddRule` / `AddRule<T>` | fix rule name or payload shape |
| `validation.jsonPatch.idImmutable` / `unsupportedOperation` / `applyFailed` | 400 | bad JSON Patch | see `references/customizing.md` |

`db.insert-error` is the default on `DatabaseInsertError`, but **`HandleInsertAsync` always sets `ErrorKey` to `no-entities-to-change`** — consumers should not expect `db.insert-error` from stock `InsertAsync`. Unhandled `DbUpdateException` from EF still surfaces as **500** from the host unless you catch it.

## Symptom → cause → fix

| Symptom | Cause | Fix |
|---|---|---|
| `MissingDtoMappingException` at startup or on `TResult` read | no `IDtoMapping` for that entity/DTO pair, or assembly not in `Assemblies` | add a mapping class per `templates/DtoMappings.cs.txt` / `references/add-crud-feature.md` step 3; list the assembly in `AddBaseCrudService`. Message text: `No IDtoMapping found for {Entity} → {Dto}.` or `… required by service {Service}.` (see `MissingDtoMappingException` in `BaseCrud.Abstractions`) |
| `DuplicateDtoMappingException` at startup | two classes map the same entity/DTO pair | remove duplicate `IDtoMapping` |
| EF "could not be translated" on query | non-translatable call in `SelectExpression`, filter, or `customAction` | use EF-supported expressions only |
| `InvalidOperationException`: two `IFilterExpression<T>` for same entity | duplicate filter class registration | keep one filter class per entity |
| `InvalidOperationException`: **Unable to resolve service** for `I…Service` | assembly with the implementation not listed in `BaseCrudServiceOptions.Assemblies` (never scanned/registered); implementation class is **abstract** | list the correct assembly once; use a concrete `BaseCrudService` subclass (see `references/setup.md`) |
| `InvalidOperationException`: **Sequence contains no matching element** at startup during `AddBaseCrudService` | a type implementing `BaseCrudService<…>` has no interface of its own, or its own interface does **not** derive from `ICrudService` / `IEfCrudService` (discovery `.First` on the owning interface fails) | declare `I{Entity}Service : IEfCrudService<…>` on the service interface |
| Update wipes fields | `UpdateMappingToEntity` drops columns not on the DTO | copy `Id`, `Active`, audit fields, and unmapped columns from `entity` |
| `404` on `GetByIdAsync` after deactivate | reads use `Active == true` only | expected; use `GetEntityByIdAsync` only if `204` for missing is OK |
| `204` on `GetEntityByIdAsync` for missing id | null entity maps to No Content | expected; use `GetByIdAsync` for `404` |
| PATCH ignored or `415` | Newtonsoft not configured or wrong `Content-Type` | `AddNewtonsoftJson()`; `application/json-patch+json` |
| `globalFilter` has no effect | no `IGlobalFilterExpression` in the entity’s assembly | add one per entity (works since **10.2.0** when registered) |
| `400` `validation.datatable.*` on table query | bad paging, field, value, mode, or rule | fix payload; see table above |
| `InvalidFilterValueException` / `InvalidOperationException` in tests calling `GetQuery` directly | bypassed `GetAllAsync` validation | expect exceptions, or call `GetAllAsync` and assert `400` keys |

## Verify

1. `GET` unknown id via `GetByIdAsync` → `404` with `db.not-found-by-id`; same via `GetEntityByIdAsync` → `204`.
2. `POST …/query` with `rows: 0` → `400` and `validation.datatable.rows-number-below-one`.