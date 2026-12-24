---
name: basecrud
description: Use when a .NET project references BaseCrud packages (BaseCrud, BaseCrud.Abstractions, BaseCrud.EntityFrameworkCore, BaseCrud.PrimeNg, or BaseCrud.ALL), or when asked to add BaseCrud CRUD for an entity, DTOs and IDtoMapping, query with BaseCrud PrimeTableMetaData, filter/sort/page data through BaseCrud GetAllAsync, override BaseCrudService behavior, handle BaseCrud ServiceResult errors, or upgrade BaseCrud. Also use in a frontend (Angular/PrimeNG) that calls a BaseCrud API — lazy p-table, TableLazyLoadEvent, building filters/sorting/paging requests, showing BaseCrud error keys.
---

# BaseCrud

Written for **BaseCrud 10.3.x**.

## 0. Which side am I on?

Decide from **what the task changes**, not only which files exist in the repo:

- Work is UI-only (Angular/PrimeNG components, services, `p-table`, filter UI) → read `references/frontend.md`.
- Work is API/backend-only (entities, services, endpoints, EF) → backend path below.
- Full-stack (same repo has both a `.csproj` and `angular.json` / `primeng`, and the task touches both) → read **both** references; start with backend (`setup.md` / `add-crud-feature.md`), then `frontend.md`.

**Backend path:** find the installed BaseCrud version, then read `references/upgrading.md` if it is not 10.3.x.

- **NuGet packages:** check the consumer `.csproj` / `Directory.Packages.props`, or run `dotnet list package --include-transitive` and look for `BaseCrud*`; after a build you can also search `obj/project.assets.json` for `"BaseCrud`.
- **Project reference** to a local BaseCrud checkout (common in this monorepo): read the **top entry** in that repo’s `CHANGELOG.md` (do not infer version from random paths inside the BaseCrud source tree).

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
   On `BaseCrudService`, the public **virtual** entry points are the read/write methods through `UpdateAsync` (including all
   `GetAllAsync`, `GetListAsync`, `GetByIdAsync`, `InsertAsync`, and `UpdateAsync` overloads). **`PatchUpdateAsync` and
   `DeactivateByIdAsync` are not virtual** — wrap or add methods instead. Protected helpers (`GetQuery`, `HandleGetAllQueryAsync`,
   `CheckInsertValidity`, etc.) are also not virtual — compose them.
7. Sort/filter field names are case-insensitive. On **`GetAllAsync`**, unknown fields, unconvertible filter values (after
   coercion), unknown match modes, and unknown rules return **`400`** with a `validation.datatable.*` key — not an exception.
   Calling **`ExpressionBuilder.BuildFilterExpression`** or **`GetQuery`** yourself bypasses that validation: unknown match mode
   throws **`InvalidFilterValueException`**; unknown rule throws **`InvalidOperationException`**.
8. Filters work on **entity** properties. Anything else the frontend needs must be a named rule (`AddRule`).

## Verify

1. `dotnet build`
2. Start the app once — startup validates DTO mappings.
3. Call one endpoint (the project's `.http` file, Swagger, or a test) and check the status code and body.