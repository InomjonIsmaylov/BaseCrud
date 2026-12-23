# BaseCrud frontend (Angular + PrimeNG)

Self-contained guide for agents building or changing a UI that calls a **BaseCrud 10.2.x** API. The Angular app may live in another repository.

## When to use

- Lazy `p-table` backed by `POST …/query` with `PrimeTableMetaData`.
- Column filters, named rules, optional global search, sorting, paging.
- Showing API validation and domain errors from `ServiceError` bodies.

Backend counterpart: `references/querying.md`, `references/customizing.md`, `references/errors-troubleshooting.md`.

## Endpoint contract

Stock backend templates protect every route with authorization:

- MVC: `[Authorize]` on `{{Entities}}Controller` (`templates/Controller.cs.txt`).
- Minimal APIs: `.RequireAuthorization()` on the route group (`templates/MinimalApiEndpoints.cs.txt`).

**Frontend:** register an `HttpInterceptor` (or functional interceptor) that attaches the access token your API expects (commonly `Authorization: Bearer …`). Without it, calls return **`401 Unauthorized`** (often no BaseCrud `ServiceError` body). Handle `401` by redirecting to login or refreshing the token; do not treat it like datatable validation.

Confirm the exact base path and entity segment with the backend or OpenAPI.

| Operation | Method | Path (templates) | Body | Success |
|---|---|---|---|---|
| Paged list | `POST` | `/api/{{Entities}}/query` | `PrimeTableMetaData` JSON | `200` `{ "items": T[], "totalItems": number }` |
| Details | `GET` | `/api/{{Entities}}/{id}` | — | `200` DTO or `404` `db.not-found-by-id` |
| Create | `POST` | `/api/{{Entities}}` | details DTO JSON | `200` / `204` per mapping |
| Replace | `PUT` | `/api/{{Entities}}/{id}` | details DTO JSON (id in URL) | `200` / `204` |
| Partial update | `PATCH` | `/api/{{Entities}}/{id}` | JSON Patch | `Content-Type: application/json-patch+json`; ops `add` / `remove` / `replace` / `test` only; **never** patch `/id` |
| Soft delete | `DELETE` | `/api/{{Entities}}/{id}` | — | success often **`204 No Content`** |

Property names in JSON use **camelCase** (ASP.NET default serialization matches `PrimeTableMetaData` `[JsonPropertyName]` attributes).

## Request body (`POST …/query`)

Example payload (rules and property names must match the entity’s filter class and properties on the backend):

```json
{
  "first": 0,
  "rows": 20,
  "sortField": "name",
  "sortOrder": 1,
  "globalFilter": "acme",
  "filters": {
    "age": { "value": 18, "matchMode": "greaterThanOrEqual" },
    "status": { "value": [0, 1], "matchMode": "in" },
    "name": { "value": "phone", "matchMode": "contains" },
    "onlyMine": { "value": null, "matchMode": "rule" },
    "overdueDays": { "value": { "min": 30 }, "matchMode": "rule" }
  }
}
```

Field rules:

- **`first`** — zero-based offset; must be **≥ 0** or `400` `validation.datatable.first-number-below-one`.
- **`rows`** — page size; must be **≥ 1** or `400` `validation.datatable.rows-number-below-one`.
- **`sortField`** — one entity property name (camelCase accepted; matching is case-insensitive). Unknown property → `400` `validation.datatable.invalid-sort-field`.
- **`sortOrder`** — **`1`** ascending, **`-1`** descending; any other value is treated as descending on the server. Ties break by entity **`id`** ascending.
- **`globalFilter`** — plain string. Since **10.2.0**, search runs only if the entity’s assembly defines **`IGlobalFilterExpression<TEntity, TKey>`**; otherwise the field is ignored. Confirm with the backend before building UI for it.
- **`filters`** — map of filter key → `{ "value", "matchMode" }` (see cookbook). Since **10.2.0**, multiple keys are combined with **AND** (each becomes its own `Where`).

## Filter cookbook

### Keys

- **Entity property** — must exist on the **entity**, not only on the list DTO. Names are case-insensitive.
- **Named rule** — key is the rule name registered with `AddRule` / `AddRule<T>`; **`matchMode` must be `"rule"`**.

### One constraint per key

BaseCrud accepts **one** `FilterMetadata` object per filter key. Send **one active constraint per column** in the UI (see PrimeNG adapter). Filters whose **`value` is `null`** (cleared PrimeNG filter) are **skipped**. All non-skipped filters are **AND**ed.

### Match modes

| Match mode | Field types | Value |
|---|---|---|
| `equals`, `notEquals` (also `is`, `isNot`) | any | scalar |
| `contains`, `startsWith`, `endsWith` | string | string |
| `lessThan`, `lessThanOrEqual`, `greaterThan`, `greaterThanOrEqual` | number, date | scalar |
| `in`, `notIn` | any | JSON array |
| `dateIs`, `dateIsNot`, `dateBefore`, `dateAfter` | date | **`yyyy-MM-dd`** (whole calendar day; `dateIsNot` also matches **`null`** dates) |
| `before`, `after` (legacy) | date | ISO-8601 instant string (exact point in time) |
| `rule` | — (key is rule name) | `null` for value-less rules, or the JSON shape the rule expects |
| omitted / `null` `matchMode` | any | treated as **`equals`** on the server |

PrimeNG mode strings map through `PrimeNgExtensions.TryConvertToConstraintsEnum` in the BaseCrud package. An **unrecognized** `matchMode` string (not in the table and not `rule`) → **`400`** `validation.datatable.invalid-match-mode`.

### Value conversion

The server coerces JSON values to the property type: numbers, numeric strings, ISO date strings, GUID strings, enum **numbers or names**, booleans, arrays for `in` / `notIn`. If coercion fails or the mode does not apply to the type → **`400`** `validation.datatable.invalid-filter-value`.

**Dates:** for `dateIs`, `dateIsNot`, `dateBefore`, `dateAfter`, send the user’s **local calendar day** as `yyyy-MM-dd`. `JSON.stringify(new Date())` uses UTC and can shift the day; use the `toBaseCrudMeta` adapter (or the same `toLocalDay` logic) when PrimeNG gives you a `Date`.

### Datatable validation errors (`400`)

| `errorKey` | Typical cause |
|---|---|
| `validation.datatable.invalid-filter-field` | key is not an entity property (and not handled as a rule) |
| `validation.datatable.invalid-filter-value` | value not convertible or mode wrong for type |
| `validation.datatable.invalid-match-mode` | unknown `matchMode` string |
| `validation.datatable.invalid-rule` | unknown rule name, or value vs value-less mismatch with `AddRule` |
| `validation.datatable.invalid-sort-field` | `sortField` not on entity |

Full list: `references/errors-troubleshooting.md` (keys verified in `ErrorKeys.Validation.Datatable`).

### Recipes (filter JSON only)

**Text search**

```json
"name": { "value": "phone", "matchMode": "contains" }
```

**Status multiselect**

```json
"status": { "value": [0, 1], "matchMode": "in" }
```

**Boolean column or checkbox**

```json
"isActive": { "value": true, "matchMode": "equals" }
```

**“Only mine” / “In stock” toggle (value-less rule)**

```json
"onlyMine": { "value": null, "matchMode": "rule" }
```

Backend must register `AddRule("onlyMine", …)` (or `inStock`, etc.).

**Numeric or date range**

One key holds only **one** constraint. For ranges, ask the backend for a rule, e.g. `priceBetween`:

```json
"priceBetween": { "value": { "from": 10, "to": 50 }, "matchMode": "rule" }
```

**Exclude values**

```json
"status": { "value": [2], "matchMode": "notIn" }
```

## PrimeNG adapter

Copy `templates/frontend/basecrud.ts.txt` into the Angular project as `basecrud.ts` (adjust import paths).

| Export | Role |
|---|---|
| `toBaseCrudMeta(event, extraFilters?)` | Maps `TableLazyLoadEvent` → `PrimeTableMetaData` for `HttpClient.post`. Merges `extraFilters` (e.g. toggles) after column filters. Drops extra menu constraints and non-first multi-sort columns. Formats `date*` modes to `yyyy-MM-dd`. Skips PrimeNG’s `global` filter entry; use `globalFilter` on the event or set `globalFilter` on the returned object. |
| `rule(value?)` | Builds `{ matchMode: 'rule', value }`; default `value` is `null` for value-less rules. |
| `baseCrudErrors(error)` | Parses failed `HttpClient` responses into `ServiceError[]`. |

**Table layout:** use **`filterDisplay="row"`** so each column contributes at most one constraint — what BaseCrud supports. Filter menu mode with multiple constraints per field: only the **first non-empty** constraint is kept.

**Example component:** `templates/frontend/lazy-table.component.ts.txt` + `lazy-table.component.html.txt` — rename `.txt` to `.ts` / `.html`, fix `templateUrl`, wire your API base URL.

- **Angular 17+** — uses `@for` control flow and standalone components.
- **PrimeNG 17–18+** — table templates use `#header` / `#body`; on older PrimeNG use `pTemplate="header"` / `pTemplate="body"` and `pTemplate="filter"` on the column filter template instead of `#filter`.

`TableLazyLoadEvent` is imported from `primeng/table`. Types were checked against PrimeNG’s public API names for 17+; this repo does not run an Angular build — verify in your app after copying.

## Errors in the UI

Failed API responses (except bare **`401`** / **`403`** from auth middleware) usually serialize **`ServiceError[]`**:

```json
[
  {
    "errorMessage": "…",
    "errorKey": "validation.datatable.invalid-filter-field",
    "description": null
  }
]
```

Sometimes a single object is returned; `baseCrudErrors` handles both.

- **Translate by `errorKey`** for stable copy; show `errorMessage` as fallback.
- Suggested user-facing messages for datatable keys:

| `errorKey` | Suggested message |
|---|---|
| `validation.datatable.invalid-filter-field` | That filter is not available on this list. |
| `validation.datatable.invalid-filter-value` | Check the filter value or type. |
| `validation.datatable.invalid-match-mode` | This filter mode is not supported. |
| `validation.datatable.invalid-rule` | That saved filter is not configured on the server. |
| `validation.datatable.invalid-sort-field` | You cannot sort by this column. |
| `validation.datatable.first-number-below-one` | Invalid page offset. |
| `validation.datatable.rows-number-below-one` | Page size must be at least 1. |

On **`500`**, show a generic failure message and log `errorMessage` / correlation id; do not expose stack details.

## Coordinating with backend agents

- Use only **entity property names** and **registered rule names** from the backend filter class (`IFilterExpression<TEntity>`, `AddRule` — see `references/customizing.md`).
- Need a new filter shape (range, “only mine”, computed flag) → request a **named rule** with: rule name, value type (or value-less), and meaning. Do not encode business logic in ad-hoc string `value`s.
- Before shipping **global search**, confirm `IGlobalFilterExpression` exists for the entity (fixed in **10.2.0**).
- Align **PATCH** content type and forbidden `/id` paths with backend Newtonsoft JSON Patch setup.

## Verify

1. `POST /api/{Entities}/query` with `{ "first": 0, "rows": 10 }` → table fills; `totalItems` matches.
2. Clear a column filter → request omits that key or sends `null` value → row set widens.
3. Invalid column name → `400` and `validation.datatable.invalid-filter-field` in the UI via `baseCrudErrors`.
4. Authenticated vs anonymous → `401` without token when the API uses the stock `[Authorize]` / `RequireAuthorization()` templates.