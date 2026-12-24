# Upgrade BaseCrud

## When to use

The consuming project references a BaseCrud package version below **10.3.x** (see `.csproj` / `Directory.Packages.props`) or you need release-to-release behavior notes.

Read `CHANGELOG.md` in the BaseCrud repo for full detail. Summary by version:

## 1.x → 2.0

- **Changes:** AutoMapper removed; DTO mapping is explicit `IDtoMapping<TEntity, TDto, TKey>` classes; inject `IDtoMappingRegistry` instead of `IMapper`.
- **Consumer edits:** add mapping classes, update service constructors, remove AutoMapper profiles for CRUD DTOs.
- **Guide:** [migration 2.0](https://inomjonismaylov.github.io/BaseCrud/docs/migration-2.0.html) (source: `docs/docs/migration-2.0.md` in the BaseCrud repo).

## 10.0.0

- **Changes (commit `07b1637`):** all packages target **`net10.0`** (from `net8.0`); EF Core **10**; **Ardalis.SmartEnum** 9; aligned Microsoft.* 10.x dependencies. EF Core 10 dropped the `Expression<Func<SetPropertyCalls<T>, SetPropertyCalls<T>>>` `ExecuteUpdateAsync` overload — setter-based `PatchUpdateAsync` now takes `Action<UpdateSettersBuilder<T>>`.
- **Consumer edits:** retarget consuming apps to `net10.0` when upgrading to 10.x packages; update setter patch call sites to a **statement lambda**:

```csharp
await service.PatchUpdateAsync(id, s => { s.SetProperty(x => x.Name, "foo"); }, user);
```

Consumers staying on **net8.0** are unaffected: NuGet resolves by target framework and continues to serve them **2.0.0** (per commit `07b1637`).

## 10.0.1

- **Changes:** `GetByIdAsync<TResult>`, `GetAllAsync<TResult>`, `GetListAsync<TResult>` added.
- **Consumer edits:** none required.

## 10.0.2

- **Changes:** paged queries always apply a final `OrderBy Id` tie-breaker.
- **Consumer edits:** none required; page order may shift when sort keys collide.

## 10.1.0

- **Changes:** case-insensitive sort/filter fields; unknown sort/filter field → `400` `validation.datatable.*` instead of HTTP 500; filter values coerced to property types; `in` / `notIn` fixed in `ExpressionBuilder`.
- **Consumer edits:** stop client-side field-name capitalization workarounds; handle `400` with `validation.datatable.invalid-sort-field` / `validation.datatable.invalid-filter-field` / `validation.datatable.invalid-filter-value` in UI and tests.

## 10.2.0

- **Changes:**
  - **Global search fix:** `globalFilter` now applies via `IGlobalFilterExpression<TEntity, TKey>` from the entity’s assembly (one per entity); previously never applied.
  - **`DeactivateByIdAsync` + `customAction`:** row outside scope → `404`, row unchanged (security fix).
  - Null-value filters skipped; multiple filters/rules ANDed without EF 500.
  - `notIn` works; `dateIs` / `dateIsNot` / `dateBefore` / `dateAfter` compare whole calendar days (`dateIsNot` includes `null` dates; `9999-12-31` safe); legacy `is` / `isNot` / `before` / `after` stay exact.
  - New `ExpressionConstraintsEnum`: `DateIs`, `DateIsNot`, `DateBefore`, `DateAfter`; custom `Equals` property filters do not apply to `date*` modes.
  - Unknown match mode → `400` `validation.datatable.invalid-match-mode` (`InvalidFilterValueException` when calling `ExpressionBuilder` / `GetQuery` directly). Code that reads `FilterExpressionMetaData` directly must check `UnknownMatchModeFilters` first.
  - Unknown rule / rule shape mismatch → `400` `validation.datatable.invalid-rule` (direct `ExpressionBuilder` still throws).
  - Several hosts in one process OK for integration tests (filter scan skipped per assembly); duplicate `IFilterExpression<T>` → `InvalidOperationException` at startup.
- **Consumer edits:**
  - Register `IGlobalFilterExpression` per entity if you use `globalFilter`.
  - Rely on `customAction` for tenant/owner checks on **delete** (not only reads).
  - Remove test workarounds that guarded one-time filter registration across factories.
  - Optional: stop stripping null filters client-side (no longer required to avoid 500).
  - Clients that relied on unknown match modes behaving like `equals` must send `equals` explicitly.
  - Send date-mode values as local `yyyy-MM-dd`. For `DateTimeOffset` columns a date-only value is a UTC calendar day (previously the server's local offset); send an explicit offset to match a day in another zone.
  - Re-register custom date handling on `DateIs` / `DateIsNot` / `DateBefore` / `DateAfter` if you previously hooked only `Equals`.

## 10.3.0

- **Changes:** `GetAllAsync` filters and sorts by fields of the returned DTO as well (e.g. `languageCode` mapped as `t.Language.Code`); `IFilterExpression<TEntity>` works for entities with `required` members; `"filters": null` no longer fails; new opt-in `IgnoreCaseInTextFilters`.
- **Consumer edits:** none required. Hand-written filter/sort code for navigation or computed DTO fields can be removed.

## After upgrading

1. Bump `BaseCrud.ALL` (or individual packages) to the target **10.3.x** line matching your .NET major.
2. `dotnet build` — fix `IDtoMapping` / API breaks from older majors first.
3. Run integration tests that cover `POST …/query`, PATCH, multi-host startup, `globalFilter`, and scoped `DeactivateByIdAsync`.
4. Refresh frontend filter payloads per `references/frontend.md` when on 10.1+ / 10.2+.

---

Source of truth: `CHANGELOG.md` in the BaseCrud repo.