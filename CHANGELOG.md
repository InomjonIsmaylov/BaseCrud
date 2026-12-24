# Changelog

> Maintainers: a behavior change must also update `skills/basecrud/SKILL.md` (version line) and
> `skills/basecrud/references/upgrading.md`.

## 10.3.0

- `GetAllAsync` can now filter and sort by fields of the returned DTO, not only by entity properties.
  A name that is not an entity property is looked up in the `SelectExpression` of the requested DTO, so
  `LanguageCode = t.Language.Code` makes `languageCode` work in `filters` and `sortField` with all match
  modes. Previously such names returned `400 Bad Request`.
  - An entity property wins over a DTO field with the same name, so existing requests are unchanged.
  - Only single values assigned in an object initializer (`new Dto { ... }`) are available. Collections,
    nested objects and `[JsonIgnore]` members still return `400`.
  - The mapped expression must be translatable by EF Core. A field mapped with a custom C# method can
    be returned, but filtering or sorting by it now fails with an EF Core translation error (HTTP 500).
- `IFilterExpression<TEntity>` no longer requires `TEntity : new()`, so it can be used for entities with
  `required` members (previously compiler error CS9040).
- Added an option to ignore case in text filters, off by default:
  `new BaseCrudServiceOptions { Assemblies = [...], IgnoreCaseInTextFilters = true }`, or override the protected
  `IgnoreCaseInTextFilters` property in one service. It applies to `equals`, `notEquals`, `contains`, `startsWith`,
  `endsWith`, `in` and `notIn` on text fields by comparing lower-cased values, so a plain index on the column is not
  used; add an index on `lower(column)` for large tables. Custom filters, rules, global search and sorting are
  not affected.
- Fixed: a request with `"filters": null` failed with HTTP 500; it now means "no filters".
- Added `ExpressionBuilder<TEntity>(LambdaExpression projection)`, `ExpressionBuilder<TEntity>.HasField(string)`
  and a protected `GetQuery(IDataTableMetaData, ExpressionBuilder<TEntity>)` overload.

## 10.2.0

- Fixed: sending two or more column filters (or two or more rules of the same kind) failed with an
  EF Core translation error (HTTP 500). Each filter and rule is now applied as its own `Where`;
  the public `ExpressionBuilderHelper.And` helper was fixed too.
- PrimeNG's short comparison match modes `lt`, `lte`, `gt`, `gte` (sent by PrimeNG's built-in
  numeric column filters) are now accepted as aliases of `lessThan`, `lessThanOrEqual`,
  `greaterThan`, `greaterThanOrEqual`.
- Rules can now take an object value, e.g. `AddRule<PriceRange>("priceBetween", ...)` with
  `{ "value": { "from": 10, "to": 50 }, "matchMode": "rule" }` (property names case-insensitive;
  works with System.Text.Json, `PrimeTableMetaConverter` and Newtonsoft). Previously such values
  failed with `400 invalid-filter-value` (or `500` with `PrimeTableMetaConverter`). Custom rule and
  property predicates are now inlined into the query instead of invoked, so EF Core can translate
  member access on the value.
- **Behavior change:** global search (`globalFilter` with an `IGlobalFilterExpression<TEntity>`) was
  never applied because of a broken type lookup. It now uses the `IGlobalFilterExpression<TEntity, TKey>`
  for the service's entity, found in the entity's assembly (one non-abstract class with a parameterless
  constructor per entity). Previously dead global filter classes now run on every request that sends
  `globalFilter`.
- **Security fix:** `DeactivateByIdAsync` ignored its `customAction`, so a tenant/owner scope did not
  protect deactivation. A row outside the scope (active or not) now returns `404 Not Found` and is
  not changed.
- Fixed: starting a second host in the same process (e.g. several `WebApplicationFactory` instances
  in integration tests) threw `ArgumentException` while registering custom filters. An assembly
  that was already scanned is now skipped. Two `IFilterExpression<T>` classes for the same entity
  now throw `InvalidOperationException` with a clear message (previously `ArgumentException`).
- A filter whose value is `null` (how PrimeNG reports a cleared column filter) is now ignored
  instead of failing with `ArgumentNullException` (HTTP 500). With System.Text.Json, a JSON `null`
  rule value is now recognized as a value-less rule.
- The `notIn` match mode and PrimeNG's date match modes `dateIs`, `dateIsNot`, `dateBefore`,
  `dateAfter` now work through `PrimeTableMetaData` (they previously ran as `equals`).
  A missing match mode still means `equals`.
- **Behavior change:** the date match modes compare whole calendar days, like PrimeNG:
  `dateIs` matches any time on that day, `dateIsNot` matches other days and rows with a `null`
  date, `dateBefore` matches earlier days, `dateAfter` matches later days. `9999-12-31` is
  handled without overflow. The legacy `is`, `isNot`, `before`, `after` modes stay exact.
  Send date values as `yyyy-MM-dd` (local day) to avoid a UTC day shift. For `DateTimeOffset`
  columns a date-only value is a UTC calendar day (previously the server's local offset); a value
  with an explicit offset (e.g. `2026-03-05T00:00:00+02:00`) uses the day in that offset.
  New `ExpressionConstraintsEnum` members: `DateIs`, `DateIsNot`, `DateBefore`, `DateAfter`.
- **Behavior change:** custom property filters registered for `Equals` no longer apply to the
  `date*` modes; register them for the new constraints if needed.
- **Behavior change:** an unknown match mode now returns `400 Bad Request` with error key
  `validation.datatable.invalid-match-mode` instead of silently running as `equals`.
  Calling `ExpressionBuilder` / `GetQuery` directly with an unknown match mode throws
  `InvalidFilterValueException`. `PrimeNgExtensions.ConvertToConstraintsEnum` keeps its fallback;
  use the new `PrimeNgExtensions.TryConvertToConstraintsEnum` to detect unknown modes.
  `PrimeTableMetaData.FilterExpressionMetaData` now skips filters with an unknown match mode (so MVC
  model validation cannot fail on it); code that reads it directly should check
  `UnknownMatchModeFilters` first.
- **Behavior change:** an unknown rule name (`matchMode: "rule"`) now returns `400 Bad Request` with
  error key `validation.datatable.invalid-rule` instead of throwing `InvalidOperationException`
  (HTTP 500). Calling `ExpressionBuilder` directly still throws.
- Added `ExpressionBuilder<TEntity>.HasRule(string)`, `ExpressionBuilder<TEntity>.HasRuleFilter(string)`
  and the default-implemented `IDataTableMetaData.UnknownMatchModeFilters`.
- Added an agent skill under `skills/basecrud/` (see `docs/docs/ai-agents.md`).

## 10.1.0

- Sort and filter field names are now matched case-insensitively, so the camelCase names a JSON
  client sees (e.g. `key`, `fullName`, `languageId`) work as `sortField` and `filters` keys.
  An exact-case match is preferred; a name that matches several properties only when case is
  ignored (e.g. `name` for an entity with both `Name` and `NAME`) is treated as unknown.
- **Behavior change:** `GetAllAsync` now returns `400 Bad Request` with a
  `DataTableValidationServiceError` for an unknown sort or filter field, instead of throwing
  `ArgumentException` (which surfaced as HTTP 500). Error keys:
  `validation.datatable.invalid-sort-field` and `validation.datatable.invalid-filter-field`.
  Calling `ExpressionBuilder` methods directly still throws `ArgumentException` for unknown fields.
- Filter values are now converted to the filtered property's type before comparing. A JSON number read
  by Newtonsoft (`long`/`double`) or System.Text.Json (`JsonElement`) now works against `int`, `int?`,
  `decimal`, enums, `Guid`, dates, etc. Previously this failed with
  "The binary operator LessThan is not defined for the types 'System.Int32' and 'System.Int64'".
- The `in` / `notIn` match modes now work (they previously built an invalid expression), and
  `PrimeTableMetaConverter` no longer throws on array filter values.
- **Behavior change:** a filter value that can not be converted (e.g. `"abc"` or `1.5` for an `int`
  property) or a match mode that does not apply to the property type (e.g. `startsWith` on a number)
  now returns `400 Bad Request` with error key `validation.datatable.invalid-filter-value`.
  `ExpressionBuilder` throws `InvalidFilterValueException` (an `ArgumentException`) in these cases.
- Added `ExpressionBuilder<TEntity>.TryResolveProperty(string, out PropertyInfo?)`.
