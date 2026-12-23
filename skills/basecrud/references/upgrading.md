# Upgrade BaseCrud

## When to use

The consuming project references a BaseCrud package version below **10.2.x** (see `.csproj` / `Directory.Packages.props`) or you need release-to-release behavior notes.

Read `CHANGELOG.md` in the BaseCrud repo for full detail. Summary by version:

## 1.x → 2.0

- **Changes:** AutoMapper removed; DTO mapping is explicit `IDtoMapping<TEntity, TDto, TKey>` classes; inject `IDtoMappingRegistry` instead of `IMapper`.
- **Consumer edits:** add mapping classes, update service constructors, remove AutoMapper profiles for CRUD DTOs.
- **Guide:** [migration 2.0](https://inomjonismaylov.github.io/BaseCrud/docs/migration-2.0.html) (source: `docs/docs/migration-2.0.md` in the BaseCrud repo).

## 10.0.1

- **Changes:** `GetByIdAsync<TResult>`, `GetAllAsync<TResult>`, `GetListAsync<TResult>` added.
- **Consumer edits:** none required.

## 10.0.2

- **Changes:** paged queries always apply a final `OrderBy Id` tie-breaker.
- **Consumer edits:** none required; page order may shift when sort keys collide.

## 10.1.0

- **Changes:** case-insensitive sort/filter fields; unknown sort/filter field → `400` `validation.datatable.*` instead of HTTP 500; filter values coerced to property types; `in` / `notIn` fixed in `ExpressionBuilder`.
- **Consumer edits:** stop client-side field-name capitalization workarounds; handle `400` with `validation.datatable.invalid-sort-field` / `invalid-filter-field` / `invalid-filter-value` in UI and tests.

## 10.2.0

- **Changes:**
  - Null-value filters skipped; multiple filters/rules ANDed without EF 500.
  - `notIn` works; `dateIs` / `dateIsNot` / `dateBefore` / `dateAfter` compare whole calendar days (`dateIsNot` includes `null` dates; `9999-12-31` safe); legacy `is` / `isNot` / `before` / `after` stay exact.
  - New `ExpressionConstraintsEnum`: `DateIs`, `DateIsNot`, `DateBefore`, `DateAfter`; custom `Equals` property filters do not apply to `date*` modes.
  - Unknown match mode → `400` `validation.datatable.invalid-match-mode` (`InvalidFilterValueException` when calling `ExpressionBuilder` / `GetQuery` directly).
  - Unknown rule → `400` `validation.datatable.invalid-rule` (direct `ExpressionBuilder` still throws).
  - Several hosts in one process OK for integration tests (filter scan skipped per assembly); duplicate `IFilterExpression<T>` → `InvalidOperationException` at startup.
- **Consumer edits:**
  - Remove test workarounds that guarded one-time filter registration across factories.
  - Optional: stop stripping null filters client-side (no longer required to avoid 500).
  - Clients that relied on unknown match modes behaving like `equals` must send `equals` explicitly.
  - Send date-mode values as local `yyyy-MM-dd`.
  - Re-register custom date handling on `DateIs` / `DateIsNot` / `DateBefore` / `DateAfter` if you previously hooked only `Equals`.

## After upgrading

1. Bump `BaseCrud.ALL` (or individual packages) to the target **10.2.x** line matching your .NET major.
2. `dotnet build` — fix `IDtoMapping` / API breaks from older majors first.
3. Run integration tests that cover `POST …/query`, PATCH, and multi-host startup.
4. Refresh frontend filter payloads per `references/frontend.md` when on 10.1+ / 10.2+.

---

Source of truth: `CHANGELOG.md` in the BaseCrud repo.