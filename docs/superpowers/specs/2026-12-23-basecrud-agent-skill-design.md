# BaseCrud agent skill — Design Spec

**Date:** 2026-12-23  
**Status:** Approved for implementation planning  
**Impact:** New `skills/basecrud/` folder (docs-only, not shipped in NuGet), new test + CI workflow, docs page

## Problem

AI coding agents working in projects that consume BaseCrud do not know the library's contract.
They register services in DI by hand, forget `IDtoMapping` implementations, write
`SelectExpression`s EF cannot translate, drop `Id`/`Active` in `UpdateMappingToEntity`, ignore
`ServiceResult` failures, and override methods where a `customAction` would do. The docs site
covers only first-time setup and says nothing about customization, error keys, or upgrades.

## Goals

- One agent skill that lets an agent in a **consumer project** set up BaseCrud, add a full CRUD
  feature, query, customize, handle errors, and upgrade — and know which of these to do for a
  given request
- Skill lives in this repo, versioned with the packages; consumers copy it into
  `.cursor/skills/`, `.claude/skills/`, or `.agents/skills/`
- Every API name in the skill exists in `src/`; templates are proven to compile in CI
- Endpoint scaffolding follows the consumer's existing style (controllers or Minimal APIs)

## Non-goals

- A skill for agents maintaining the BaseCrud repo itself
- Shipping the skill inside NuGet packages or auto-installing it
- Generating code via a CLI/source generator — the skill instructs, the agent writes code
- Rewriting the existing docs site content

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
  override BaseCrudService behavior, handle ServiceResult errors, or upgrade BaseCrud.
```

### Body sections, in order

1. **Version** — "Written for BaseCrud 10.1.x." Instruct the agent to read the BaseCrud package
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
   - Sort/filter field names are case-insensitive; unknown fields and unconvertible values come
     back as `400` with `validation.datatable.*` keys, not exceptions.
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
  `first < 0`
- Only active rows are returned by default (`QueryableOfActive`); deactivation is soft

### `customizing.md`

Decision ladder, cheapest first:

1. `customAction: ctx => ValueTask.FromResult(ctx.Queryable.Where(...))` — per-call scoping using
   `CrudActionContext` (`Queryable`, `UserProfile`, `DataTableMetaData`, `CancellationToken`)
2. `IFilterExpression<TEntity>` — custom per-field filter rules via `FilterExpressions<TEntity>`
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
  `400 invalid-filter-field` / `invalid-sort-field` / `invalid-filter-value`, update wiping
  fields (`UpdateMappingToEntity` not copying from `entity`), `400 db.is-deactivated` when
  updating a deactivated row, `404` when reading a deactivated row (reads use only active rows)

### `upgrading.md`

Per-version entries derived from `CHANGELOG.md`: version → behavior changes → required consumer
edits. Initial entries: 1.x → 2.0 (AutoMapper removal, link `docs/docs/migration-2.0.md`),
10.0.x (`TResult` reads, deterministic paging), 10.0.x → 10.1.0 (case-insensitive fields,
`400` instead of `ArgumentException`, filter value conversion, `in`/`notIn`).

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

Pass criteria: result builds, app starts, golden rules followed, agent opened the reference file
the router points to. Any miss is fixed in the skill text and the scenario re-run.

## Error handling

Not applicable to runtime code (skill is documentation). Failure modes are covered by the
template compile test (API drift) and scenario testing (unclear instructions).

## Open questions

None.
