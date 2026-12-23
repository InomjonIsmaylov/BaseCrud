---
name: basecrud
description: Use when a .NET project references BaseCrud, BaseCrud.Abstractions, BaseCrud.EntityFrameworkCore, BaseCrud.PrimeNg or BaseCrud.ALL, or when asked to add CRUD for an entity, add DTOs or IDtoMapping, query with PrimeTableMetaData, filter/sort/page data, override BaseCrudService behavior, handle ServiceResult errors, or upgrade BaseCrud. Also use in a frontend (Angular/PrimeNG) that calls a BaseCrud API - lazy p-table, TableLazyLoadEvent, building filters/sorting/paging requests, showing BaseCrud error keys.
---

# BaseCrud

Written for **BaseCrud 10.2.x**.

## 0. Which side am I on?

- Frontend project (`angular.json`, or `primeng` in `package.json`) → read `references/frontend.md` and stop here.
- Otherwise you are on the backend. Find the BaseCrud package version in the `.csproj`
  (`BaseCrud.ALL` or `BaseCrud.*`). If it is not 10.2.x, read `references/upgrading.md` first.

## Mental model

- `BaseCrud.Abstractions`: contracts (`ICrudService`, `IDtoMapping`, `IUserProfile`, `EntityBase`) and `AddBaseCrudService`.
- `BaseCrud`: expressions, filters, error keys, `ServiceResult`.
- `BaseCrud.EntityFrameworkCore`: `BaseCrudService` and `IEfCrudService`.
- `BaseCrud.PrimeNg`: `PrimeTableMetaData`, the data-table request body. `BaseCrud.ALL` = all of the above.
- Chain: entity → list DTO + details DTO → one `IDtoMapping` class → `I{Entity}Service : IEfCrudService<…>` →
  `{Entity}Service : BaseCrudService<…>` → registered as scoped automatically by `AddBaseCrudService`.

## Task router

| I need to… | Read | First step |
|---|---|---|
| Set up BaseCrud in a project | `references/setup.md` | Add package, implement `IUserProfile` |
| Add CRUD for an entity | `references/add-crud-feature.md` | Pick the key type |
| Build a data-table / list endpoint | `references/querying.md` | Choose the read method |
| Return a different DTO from a read | `references/querying.md` | `TResult` overloads |
| Restrict rows per user / tenant | `references/customizing.md` | `customAction` |
| Add a custom filter or global search | `references/customizing.md` | `IFilterExpression` / `IGlobalFilterExpression` |
| Expose a named filter for the frontend | `references/customizing.md` | `AddRule` |
| Partial update | `references/customizing.md` | `PatchUpdateAsync` |
| Change insert/update behavior | `references/customizing.md` | Override a public virtual method |
| Map results/errors to HTTP | `references/errors-troubleshooting.md` | `ServiceResultHttpExtensions` |
| Fix a startup / runtime error | `references/errors-troubleshooting.md` | Symptom table |
| Upgrade BaseCrud | `references/upgrading.md` | Find current → target version |
| (Frontend) Lazy data table against a BaseCrud API | `references/frontend.md` | `toBaseCrudMeta` |
| (Frontend) Column filter / named filter / global search | `references/frontend.md` | Filter cookbook |
| (Frontend) Show BaseCrud errors | `references/frontend.md` | `errorKey` → i18n |

Copy-ready code is in `templates/` (replace `{{Namespace}}`, `{{Entity}}`, `{{Entities}}`, `{{Key}}`, `{{UserKey}}`, `{{DbContext}}`).

## Golden rules

1. Never register CRUD services in DI yourself; `AddBaseCrudService` registers every service in the scanned assemblies as scoped.
2. Every DTO a service uses needs exactly one `IDtoMapping<TEntity, TDto, TKey>` in an assembly listed in
   `BaseCrudServiceOptions.Assemblies`. Missing → `MissingDtoMappingException`, duplicate → `DuplicateDtoMappingException`
   (at startup for the service's two DTOs, at call time for `TResult` reads).
3. `SelectExpression` runs inside EF queries: only EF-translatable members, no custom methods.
4. `UpdateMappingToEntity` must copy `Id`, `Active`, the audit fields and every field the DTO does not own from `entity`.
5. Always check `ServiceResult` (`TryGetResult`, `IsSuccess`, `StatusCode`, `Errors`); never assume success.
6. Prefer a `customAction` over overriding; prefer overriding a public `virtual` method over reimplementing.
   Protected helpers and `DeactivateByIdAsync` are not virtual — compose them.
7. Sort/filter field names are case-insensitive. Unknown fields, unconvertible values, unknown match modes and unknown
   rules return `400` with a `validation.datatable.*` key, not an exception.
8. Filters work on **entity** properties. Anything else the frontend needs must be a named rule (`AddRule`).

## Verify

1. `dotnet build`
2. Start the app once — startup validates DTO mappings.
3. Call one endpoint (the project's `.http` file, Swagger, or a test) and check the status code and body.