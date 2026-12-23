# BaseCrud agent skill — Design Spec

**Date:** 2026-12-23  
**Status:** Approved for implementation planning  
**Impact:** New `skills/basecrud/` folder (docs-only, not shipped in NuGet), new test + CI workflow, docs page;
backend fixes to PrimeNG filter handling (behavior change, release 10.2.0)

## Problem

AI coding agents working in projects that consume BaseCrud do not know the library's contract.
They register services in DI by hand, forget `IDtoMapping` implementations, write
`SelectExpression`s EF cannot translate, drop `Id`/`Active` in `UpdateMappingToEntity`, ignore
`ServiceResult` failures, and override methods where a `customAction` would do. The docs site
covers only first-time setup and says nothing about customization, error keys, or upgrades.

Frontend agents (Angular + PrimeNG `p-table`) have no description of the `GetAll` wire contract:
what goes into `filters`, which match modes work, how rules and global search are triggered, and
what errors look like. Worse, several PrimeNG defaults currently break or silently misbehave on
the backend (see "Backend fixes").

## Goals

- One agent skill that lets an agent in a **consumer project** set up BaseCrud, add a full CRUD
  feature, query, customize, handle errors, and upgrade — and know which of these to do for a
  given request
- Skill lives in this repo, versioned with the packages; consumers copy it into
  `.cursor/skills/`, `.claude/skills/`, or `.agents/skills/`
- Every API name in the skill exists in `src/`; templates are proven to compile in CI
- Endpoint scaffolding follows the consumer's existing style (controllers or Minimal APIs)
- Frontend agents know the exact `GetAll` request/response contract, everything they can put in a
  filter, and how to coordinate rule names with backend agents
- PrimeNG's default lazy-load payloads no longer cause 500s or silently wrong filtering

## Non-goals

- A skill for agents maintaining the BaseCrud repo itself
- Shipping the skill inside NuGet packages or auto-installing it
- Generating code via a CLI/source generator — the skill instructs, the agent writes code
- Rewriting the existing docs site content
- Backend support for PrimeNG menu-mode filter arrays (multiple constraints with `and`/`or`
  operators per field) and `multiSortMeta`; the frontend adapter flattens these instead
- Frontend frameworks other than Angular + PrimeNG (the wire contract section is still usable
  from any HTTP client)
- CI type-checking of the TypeScript template (no Node toolchain in this repo); it is validated by
  scenario testing

## Approach

**One skill: short router `SKILL.md` + focused reference files + templates (chosen).**

Rejected: several sibling skills (shared golden rules duplicate and drift; six folders to
install) and one large `SKILL.md` (~800+ lines loaded on every invocation; agents skim and miss
rules).

## Layout

```
skills/basecrud/
  SKILL.md
  references/
    setup.md
    add-crud-feature.md
    querying.md
    customizing.md
    errors-troubleshooting.md
    upgrading.md
    frontend.md
  templates/
    Entity.cs.txt
    Dtos.cs.txt
    DtoMappings.cs.txt
    IService.cs.txt
    Service.cs.txt
    Controller.cs.txt
    MinimalApiEndpoints.cs.txt
    ServiceResultHttpExtensions.cs.txt
    UserProfile.cs.txt
    frontend/
      basecrud.ts.txt
      lazy-table.component.ts.txt
      lazy-table.component.html.txt
```

Templates use the `.cs.txt` suffix so no project compiles them accidentally. Placeholders:
`{{Namespace}}`, `{{Entity}}`, `{{Entities}}` (plural, for routes/`DbSet`), `{{Key}}`
(`int`, `Guid`, …), `{{UserKey}}`, `{{DbContext}}`.

## `SKILL.md` (router, ~150 lines)

### Frontmatter

```yaml
name: basecrud
description: Use when a .NET project references BaseCrud, BaseCrud.Abstractions,
  BaseCrud.EntityFrameworkCore, BaseCrud.PrimeNg or BaseCrud.ALL, or when asked to add CRUD for
  an entity, add DTOs or IDtoMapping, query with PrimeTableMetaData, filter/sort/page data,
  override BaseCrudService behavior, handle ServiceResult errors, or upgrade BaseCrud. Also use in
  a frontend (Angular/PrimeNG) that calls a BaseCrud API — lazy p-table, TableLazyLoadEvent,
  building filters/sorting/paging requests, showing BaseCrud error keys.
```

### Body sections, in order

0. **Which side am I on?** — if the current project is a frontend (has `angular.json` /
   `package.json` with `primeng`), go straight to `references/frontend.md`; everything else in the
   router is backend.
1. **Version** — "Written for BaseCrud 10.2.x." Instruct the agent to read the BaseCrud package
   version from the consumer `.csproj`; if it differs, read `references/upgrading.md` first.
2. **Mental model** (≤ 6 lines) — package roles (Abstractions = contracts, BaseCrud = core,
   expressions, errors, `ServiceResult`; EntityFrameworkCore = `BaseCrudService`; PrimeNg =
   `PrimeTableMetaData`; ALL = everything). Chain: entity → DTO pair → `IDtoMapping` → service
   interface + implementation → automatic scoped DI registration via `AddBaseCrudService`.
3. **Task router table** — "I need to…" → reference file → first step:

   | I need to… | Read | First step |
   |---|---|---|
   | Set up BaseCrud in a project | `setup.md` | Add package, implement `IUserProfile` |
   | Add CRUD for an entity | `add-crud-feature.md` | Pick key type |
   | Build a data-table / list endpoint | `querying.md` | Choose read method |
   | Return a different DTO from a read | `querying.md` | `TResult` overloads |
   | Restrict rows per user / tenant | `customizing.md` | `customAction` |
   | Add a custom filter or global search | `customizing.md` | `IFilterExpression` / `IGlobalFilterExpression` |
   | Partial update | `customizing.md` | `PatchUpdateAsync` |
   | Change insert/update behavior | `customizing.md` | Override public virtual method |
   | Map results/errors to HTTP | `errors-troubleshooting.md` | `ServiceResult` helper |
   | Fix a startup / runtime error | `errors-troubleshooting.md` | Symptom table |
   | Upgrade BaseCrud | `upgrading.md` | Find current → target version |
   | (Frontend) Build a lazy data table against a BaseCrud API | `frontend.md` | `toBaseCrudMeta` adapter |
   | (Frontend) Add a column filter / named filter / global search | `frontend.md` | Filter cookbook |
   | (Frontend) Show BaseCrud errors in the UI | `frontend.md` | `errorKey` → i18n |
   | (Backend) Expose a named filter for the frontend | `customizing.md` | `AddRule` |

4. **Golden rules**
   - Do not register CRUD services in DI manually; `AddBaseCrudService` registers them as scoped.
   - Every DTO a service uses needs exactly one `IDtoMapping<TEntity, TDto[, TKey]>`, in an
     assembly listed in `BaseCrudServiceOptions.Assemblies`. Missing → `MissingDtoMappingException`,
     duplicate → `DuplicateDtoMappingException` (at startup for the service's DTO pair, at call
     time for `TResult` reads).
   - `SelectExpression` runs inside EF queries — only EF-translatable members, no custom methods.
   - `UpdateMappingToEntity` must carry `Id`, `Active`, and every field the DTO does not own
     over from `entity`.
   - Always inspect `ServiceResult` (`TryGetResult`, `Match`/`MatchAsync`, `StatusCode`,
     `Errors`); never assume success.
   - Prefer a `customAction` over overriding; prefer overriding a public `virtual` method over
     reimplementing the service. Protected helpers (and `DeactivateByIdAsync`) are not
     virtual — compose them.
   - Sort/filter field names are case-insensitive; unknown fields, unconvertible values, unknown
     match modes, and unknown rules come back as `400` with `validation.datatable.*` keys, not
     exceptions.
   - Filters work on **entity** properties (not DTO-only properties). Anything the frontend needs
     beyond a property comparison must be a named rule (`AddRule`) — never ask the frontend to
     encode logic in filter values.
5. **Verify** — `dotnet build`; start the app once (startup validates mappings); exercise one
   endpoint via the project's `.http` file or a test.

## Reference files

Each file uses the same skeleton: **When to use**, numbered **Steps**, **Example**,
**Pitfalls**, **Verify**.

### `setup.md`

- Package choice: `BaseCrud.ALL` vs individual packages (EF + PrimeNg + core)
- `DbContext` requirements (`DbSet<TEntity>` per entity)
- `IUserProfile` / `IUserProfile<TUserKey>` implementation and how to obtain it per request
  from `HttpContext.User` (controller base property and Minimal API parameter binding variants)
- `AddBaseCrudService(new BaseCrudServiceOptions { Assemblies = [...] })` — which assemblies:
  those containing services, `IDtoMapping`s, `IFilterExpression`s, `IGlobalFilterExpression`s
- What startup validation throws and what it means
- JSON setup notes for `PrimeTableMetaData` (`PrimeTableMetaConverter`, Newtonsoft vs
  System.Text.Json)

### `add-crud-feature.md`

0. Pick key type: `int` → `EntityBase` / `IEntity` and
   `BaseCrudService<TEntity, TDto, TDtoFull>` / `IEfCrudService<TEntity, TDto, TDtoFull>`;
   other keys → `EntityBase<TKey>` and the key-typed generics; non-`int` user key → `TUserKey`
   variants.
1. Entity
2. List DTO + details DTO implementing `IDataTransferObject<TEntity[, TKey]>` (single-DTO variant
   noted)
3. One mapping class implementing both `IDtoMapping` interfaces (`SelectExpression`,
   `InsertMappingToEntity`, `UpdateMappingToEntity`)
4. `I{{Entity}}Service : IEfCrudService<…>`
5. `{{Entity}}Service : BaseCrudService<…>, I{{Entity}}Service` taking `DbContext` +
   `IDtoMappingRegistry`
6. `DbSet` + migration (if the consumer uses migrations)
7. **Endpoints — detect style:** `ControllerBase`-derived controllers → `Controller.cs.txt`;
   `MapGroup`/`MapGet`/`MapPost` → `MinimalApiEndpoints.cs.txt`; neither → ask the user. Standard
   set: `GetAll` (POST with `PrimeTableMetaData`), `GetById`, `Insert`, `Update`, `PatchUpdate`,
   `DeactivateById`. Results go through `ServiceResultHttpExtensions`.

### `querying.md`

- Table of read methods and return shapes: `GetAllAsync` → `QueryResult<TDto>` (paged);
  `GetListAsync` / `GetFullEntityListAsync` → `IAsyncEnumerable`; `GetEntityByIdAsync` /
  `GetEntityListAsync` → entities; `GetByIdAsync` → `TDtoFull`
- `TResult` overloads (`GetByIdAsync<T>`, `GetAllAsync<T>`, `GetListAsync<T>`) and their mapping
  requirement
- `PrimeTableMetaData` fields (`first`, `rows`, `sortField`, `sortOrder`, `filters`,
  `globalFilter`), match modes incl. `in`/`notIn`, value conversion to property type,
  case-insensitive names, deterministic `Id` ordering, validation errors for `rows < 1` /
  `first < 0`. Backend-side view only; the full wire contract lives in `frontend.md` and
  `querying.md` links to it
- Only active rows are returned by default (`QueryableOfActive`); deactivation is soft

### `customizing.md`

Decision ladder, cheapest first:

1. `customAction: ctx => ValueTask.FromResult(ctx.Queryable.Where(...))` — per-call scoping using
   `CrudActionContext` (`Queryable`, `UserProfile`, `DataTableMetaData`, `CancellationToken`)
2. `IFilterExpression<TEntity>` — configured through `FilterExpressions<TEntity>`:
   - `ForProperty(e => e.Prop, p => p.HasFilter((e, v) => ..., ExpressionConstraintsEnum.X))` —
     replaces the default comparison for one property + match mode
   - `AddRule("name", e => ...)` — named filter without a value; frontend sends
     `{ "name": { "value": null, "matchMode": "rule" } }`
   - `AddRule<TValue>("name", (e, v) => ...)` — named filter with a value; frontend sends
     `{ "name": { "value": <TValue>, "matchMode": "rule" } }`
   - Rule names are the contract with the frontend: list every rule name and value type in a
     comment on the `IFilterExpression` class so frontend agents can copy them
3. `IGlobalFilterExpression<TEntity[, TKey]>` — `GlobalSearchExpression(string)` for
   `globalFilter`
4. Override a public `virtual` method on `BaseCrudService`, composing protected members:
   `DbContext`, `Set`, `QueryableOfActive`, `QueryableOfUntrackedActive`, `MappingRegistry`,
   `ExpressionBuilder`, `HandleGetAllQueryAsync`, `GetQuery`, `RetrieveDataAsync`,
   `HandleGlobalFilter`, `HandleSelection`, `CheckInsertValidity`, `CheckUpdateValidityAsync`,
   `HandleSaveChangesAsync`, `HandleUpdateAsync`, `HandleInsertAsync`; return failures via the
   `Ok`/`BadRequest`/`NotFound`/`InternalServerError` helpers. Note: `DeactivateByIdAsync` is not
   `virtual` — to change deactivation, add a new method on the service instead
5. JSON Patch: `PatchUpdateAsync` — `Id` immutable, unsupported operations rejected, apply
   failures returned as `validation.jsonPatch.*`

### `errors-troubleshooting.md`

- `ServiceResult` / `ServiceResult<T>` API and `ServiceError`, `ValidationServiceError`,
  `NotFoundServiceError`, `DataTableValidationServiceError`, `IdValidationServiceError`,
  `DatabaseUpdateError`
- Full error-key table generated from `src/BaseCrud/Errors/Keys/*.cs`: key → HTTP status →
  cause → fix (`db.*`, `validation.error`, `validation.id.*`, `validation.datatable.*`,
  `validation.jsonPatch.*`, `no-entities-to-change`)
- `ServiceResultHttpExtensions` helper (`ToActionResult()` for controllers, `ToHttpResult()` for
  Minimal APIs)
- Symptom → cause → fix list, at minimum: `MissingDtoMappingException`,
  `DuplicateDtoMappingException`, "could not be translated" (EF), service not resolvable from DI
  (assembly not in `Assemblies` / interface not inheriting `ICrudService`/`IEfCrudService`),
  `400 invalid-filter-field` / `invalid-sort-field` / `invalid-filter-value` /
  `invalid-match-mode` / `invalid-rule`, update wiping
  fields (`UpdateMappingToEntity` not copying from `entity`), `400 db.is-deactivated` when
  updating a deactivated row, `404` when reading a deactivated row (reads use only active rows)

### `upgrading.md`

Per-version entries derived from `CHANGELOG.md`: version → behavior changes → required consumer
edits. Initial entries: 1.x → 2.0 (AutoMapper removal, link `docs/docs/migration-2.0.md`),
10.0.x (`TResult` reads, deterministic paging), 10.0.x → 10.1.0 (case-insensitive fields,
`400` instead of `ArgumentException`, filter value conversion, `in`/`notIn`), 10.1.0 → 10.2.0
(the backend fixes below).

### `frontend.md`

Self-contained (usable when the Angular app is in a different repo than the API). Sections:

1. **Endpoint contract** — `GetAll` is a `POST` with a `PrimeTableMetaData` JSON body; response
   is `QueryResult<T>` = `{ "items": T[], "totalItems": number }`. Other CRUD endpoints:
   `GET {id}`, `POST` insert, `PUT {id}` update, `PATCH {id}` with
   `application/json-patch+json`, deactivate. Ask the backend (or read its OpenAPI) for actual
   routes.
2. **Request body**

   ```json
   {
     "first": 0, "rows": 10,
     "sortField": "fullName", "sortOrder": -1,
     "globalFilter": "john",
     "filters": {
       "age":      { "value": 18,          "matchMode": "greaterThanOrEqual" },
       "status":   { "value": [1, 2],      "matchMode": "in" },
       "name":     { "value": "jo",        "matchMode": "startsWith" },
       "onlyMine": { "value": null,        "matchMode": "rule" },
       "overdueDays": { "value": 7,        "matchMode": "rule" }
     }
   }
   ```

   - `first` ≥ 0 (row offset), `rows` ≥ 1 (page size)
   - `sortField`: one entity property, camelCase OK; `sortOrder`: `1` ascending, `-1` descending;
     results are always tie-broken by `id`
   - `globalFilter`: free text, applied only if the backend defines an `IGlobalFilterExpression`
     for the entity — otherwise ignored (ask backend before relying on it)
3. **Filter cookbook — what can go inside `filters`**
   - Key = entity property name (camelCase OK) **or** a rule name (with `matchMode: "rule"`)
   - All filters are combined with AND; one filter object per key
   - Match mode table (mode → applies to → value shape):
     `equals`/`notEquals` (any → scalar), `contains`/`startsWith`/`endsWith` (string → string),
     `lessThan`/`lessThanOrEqual`/`greaterThan`/`greaterThanOrEqual` (number/date → scalar),
     `in`/`notIn` (any → array), `dateIs`/`dateIsNot`/`dateBefore`/`dateAfter` and legacy
     `is`/`isNot`/`before`/`after` (date → ISO string), `rule` (rule name → `null` or rule value)
   - Values are converted to the property type server-side: numbers, numeric strings, ISO dates,
     GUID strings, enum numbers/names, booleans, arrays for `in`/`notIn`
   - `value: null` on a non-rule filter = "no filter" (cleared PrimeNG filter); it is skipped
   - Recipes: text search column, numeric range (two keys can't share a field — use a rule like
     `ageBetween` with `{ from, to }`), status multiselect (`in`), date range (rule), "only mine"
     toggle (value-less rule), boolean checkbox (`equals`)
4. **PrimeNG adapter** (`templates/frontend/basecrud.ts.txt`) — TS types `PrimeTableMetaData`,
   `FilterMetadata`, `QueryResult<T>`, `ServiceError`, and
   `toBaseCrudMeta(event: TableLazyLoadEvent): PrimeTableMetaData` which: drops null/empty
   filters, flattens menu-mode filter arrays to their first constraint with a value, maps
   `multiSortMeta` to its first entry, defaults `rows`. Plus a `p-table [lazy]="true"`
   component + template example (`lazy-table.component.*.txt`) using
   `(onLazyLoad)`, `[totalRecords]`, `filterDisplay="row"` (recommended: one constraint per
   column, matches the backend).
5. **Errors in the UI** — non-2xx bodies are `ServiceError[]`:
   `{ "errorMessage", "errorKey", "description"? }`. Map `errorKey` to i18n messages; table of
   keys a table UI will see (`validation.datatable.*`) with a suggested user message for each.
   `500` bodies have a single `ServiceError` — show a generic message.
6. **Coordinating with backend agents** — the frontend may only use entity property names and
   registered rule names. Need a new kind of filter? Request a rule (name, value type, meaning)
   from the backend; don't fake it with string tricks. Unknown rule → `400 invalid-rule`.

## Backend fixes (release 10.2.0)

PrimeNG defaults that currently fail or misbehave, and the fix:

| PrimeNG sends | Today | After |
|---|---|---|
| Cleared filter `{ value: null, matchMode: "contains" }` | `ArgumentNullException` → 500 | Skipped (no filter) |
| `notIn` | Falls through to `equals` | Maps to `ExpressionConstraintsEnum.NotIn` |
| `dateIs` / `dateIsNot` / `dateBefore` / `dateAfter` | Fall through to `equals` | Map to `Equals` / `NotEquals` / `Before` / `After` |
| Unknown match mode | Silently `equals` | `400`, new key `validation.datatable.invalid-match-mode` |
| Unknown rule name | `InvalidOperationException` → 500 | `400`, new key `validation.datatable.invalid-rule` |

Notes:
- Match-mode mapping lives in `PrimeNgExtensions.ConvertToConstraintsEnum`; an unknown mode must
  be detectable (e.g. a `TryConvert` variant) and validated in `HandleGetAllQueryAsync` next to the
  existing unknown-field checks, before `GetQuery` runs.
- Null-value skipping applies only to non-rule filters (`rule` with `null` still means a
  value-less rule).
- Rule names are validated in `HandleGetAllQueryAsync` against the registered rules
  (`CustomFilterExpressionsHandler`) before building the query.
- Calling `ExpressionBuilder` directly keeps throwing for unknown rules (consistent with 10.1.0
  field behavior).
- New tests in `BaseCrud.Tests` for each row of the table; `CHANGELOG.md` 10.2.0 entry marks the
  `400` responses as behavior changes; `Directory.Build.props` version → `10.2.0`.

## Keeping the skill accurate

- **Source of truth:** while writing, every type/member named in the skill is verified against
  `src/` (graphify query first, then targeted reads).
- **Template compile test:** new test class `SkillTemplateTests` in `BaseCrud.Tests`. It reads
  `skills/basecrud/templates/*.cs.txt`, substitutes sample values (`int` and `Guid` keys),
  and compiles them in-memory with Roslyn (`Microsoft.CodeAnalysis.CSharp`) against the
  referenced BaseCrud + ASP.NET Core + EF Core assemblies. Fails on any compile error.
  `BaseCrud.Tests` gains a `FrameworkReference` to `Microsoft.AspNetCore.App` for the controller
  and Minimal API templates.
- **CI:** existing `code_quality.yml` only runs Qodana. Add `.github/workflows/tests.yml`
  running `dotnet test src/BaseCrud.slnx` on push/PR to `master`, so the template test (and the
  existing tests) gate merges.
- **Release discipline:** add a note at the top of `CHANGELOG.md`: behavior changes must also
  update `skills/basecrud/SKILL.md` (version line) and `references/upgrading.md`.
- **Discoverability:** new `docs/docs/ai-agents.md` (+ `toc.yml` entry) explaining how to copy the
  skill into a consumer repo; one line in `README.md` pointing to it.

## Testing the skill itself

Per `writing-skills`: run three scenarios with a fresh subagent given only the skill and a
throwaway consumer project (ASP.NET Core + EF Core SQLite referencing local BaseCrud projects):

1. "Add CRUD for a `Product` entity with a `Guid` key, exposed via Minimal APIs."
2. "Only return orders that belong to the current user."
3. "App fails at startup with `MissingDtoMappingException` — fix it."
4. Frontend: in a throwaway Angular + PrimeNG app pointed at scenario 1's API, "Show products in a
   lazy table with a name search, a status multiselect, and an 'only in stock' toggle."
   Expected: uses `toBaseCrudMeta`, `contains`/`in` filters, and asks the backend for (or uses) a
   value-less rule for the toggle.

Pass criteria: result builds, app starts, golden rules followed, agent opened the reference file
the router points to; for scenario 4, the network request matches the documented contract and
returns `200`. Any miss is fixed in the skill text and the scenario re-run.

## Error handling

The skill itself is documentation; its failure modes are covered by the template compile test
(API drift) and scenario testing (unclear instructions). Backend fixes return `400` with
`DataTableValidationServiceError` and the new error keys instead of throwing, matching the
10.1.0 pattern for unknown fields.

## Open questions

None.
