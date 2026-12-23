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
- `DatabaseUpdateError` / `DatabaseInsertError` — persistence failures (`db.update-error` / `db.insert-error` defaults).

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

Keys are defined under `BaseCrud.Errors.Keys.ErrorKeys`. Status codes below match `BaseCrudService` return paths verified in source.

| Key | Status | Cause | Fix |
|---|---|---|---|
| `db.not-found-by-id` | 404 | no active row with that id | check id / row was deactivated |
| `db.is-deactivated` | 400 | updating a deactivated row | reactivate or reject in UI |
| `db.insert-error` / `db.update-error` | 400 / 500 | `DatabaseInsertError` / `DatabaseUpdateError` (e.g. patch `ExecuteUpdate` affected 0 rows → `500` with `db.update-error`) | inspect `errorMessage`; unhandled `DbUpdateException` from EF may still surface as `500` from the host |
| `no-entities-to-change` | 400 | insert/update save affected no rows | check entity state / concurrency |
| `validation.error` | 400 | generic validation | read `errorMessage` |
| `validation.id.not-zero` / `validation.id.invalid-id-should-be-default` | 400 | insert with an id set | send default id on insert |
| `validation.id.is-zero` / `validation.id.invalid-id-should-not-be-default` / `validation.id.empty-guid` | 400 | update without id | send the id |
| `validation.datatable.rows-number-below-one` | 400 | `rows < 1` | send `rows ≥ 1` |
| `validation.datatable.first-number-below-one` | 400 | `first < 0` | send `first ≥ 0` |
| `validation.datatable.invalid-sort-field` | 400 | sort field not an entity property | fix name |
| `validation.datatable.invalid-filter-field` | 400 | filter key not an entity property | fix name or use a rule |
| `validation.datatable.invalid-filter-value` | 400 | value not convertible / mode not applicable to type | fix value or mode |
| `validation.datatable.invalid-match-mode` | 400 | unknown match mode | use a listed mode (see `frontend.md`) |
| `validation.datatable.invalid-rule` | 400 | rule not registered (or value/no-value mismatch) | register with `AddRule` / `AddRule<T>` |
| `validation.jsonPatch.idImmutable` / `unsupportedOperation` / `applyFailed` | 400 | bad JSON Patch | see `references/customizing.md` |

## Symptom → cause → fix

| Symptom | Cause | Fix |
|---|---|---|
| `MissingDtoMappingException` at startup or on `TResult` read | no `IDtoMapping` for that entity/DTO pair, or assembly not in `Assemblies` | add mapping class; list assembly in `AddBaseCrudService` |
| `DuplicateDtoMappingException` at startup | two classes map the same entity/DTO pair | remove duplicate `IDtoMapping` |
| EF "could not be translated" on query | non-translatable call in `SelectExpression`, filter, or `customAction` | use EF-supported expressions only |
| `InvalidOperationException`: two `IFilterExpression<T>` for same entity | duplicate filter class registration | keep one filter class per entity |
| `InvalidOperationException`: unable to resolve `I…Service` | assembly not scanned, interface does not extend `ICrudService` / `IEfCrudService`, or implementation abstract | fix `Assemblies`, interface, concrete service class |
| Update wipes fields | `UpdateMappingToEntity` drops columns not on the DTO | copy `Id`, `Active`, audit fields, and unmapped columns from `entity` |
| `404` after deactivate on read | reads use `Active == true` only | expected; deactivated rows are hidden |
| PATCH ignored or `415` | Newtonsoft not configured or wrong `Content-Type` | `AddNewtonsoftJson()`; `application/json-patch+json` |
| `globalFilter` has no effect | no `IGlobalFilterExpression` in the entity’s assembly | add global filter (see `references/customizing.md`) |
| `400` `validation.datatable.*` on table query | bad paging, field, value, mode, or rule | fix payload; see table above |
| `InvalidFilterValueException` / `InvalidOperationException` in tests calling `GetQuery` directly | bypassed `GetAllAsync` validation | expect exceptions, or call `GetAllAsync` and assert `400` keys |

## Verify

1. Force a known failure (e.g. `GET` with unknown id) → `404` body is `[{ "errorKey": "db.not-found-by-id", … }]`.
2. `POST …/query` with `rows: 0` → `400` and `validation.datatable.rows-number-below-one`.