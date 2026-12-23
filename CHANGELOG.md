# Changelog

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
