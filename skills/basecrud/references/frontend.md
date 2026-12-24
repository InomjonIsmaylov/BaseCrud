# BaseCrud frontend (Angular + PrimeNG)

Self-contained guide for agents building or changing a UI that calls a **BaseCrud 10.3.x** API. The Angular app may live in another repository.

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
    "age": { "value": 18, "matchMode": "gte" },
    "status": { "value": [0, 1], "matchMode": "in" },
    "name": { "value": "phone", "matchMode": "contains" },
    "onlyMine": { "value": null, "matchMode": "rule" },
    "priceBetween": { "value": { "from": 10, "to": 50 }, "matchMode": "rule" }
  }
}
```

Field rules:

- **`first`** — zero-based offset; must be **≥ 0** or `400` `validation.datatable.first-number-below-one`.
- **`rows`** — page size; must be **≥ 1** or `400` `validation.datatable.rows-number-below-one`.
- **`sortField`** — one entity property or, since **10.3.0**, a single-value field of the returned DTO (camelCase accepted; matching is case-insensitive). Unknown field → `400` `validation.datatable.invalid-sort-field`.
- **`sortOrder`** — **`1`** ascending, **`-1`** descending; any other value is treated as descending on the server. Ties break by entity **`id`** ascending.
- **`globalFilter`** — plain string. Since **10.2.0**, search runs only if the entity’s assembly defines **`IGlobalFilterExpression<TEntity, TKey>`**; otherwise the field is ignored. Confirm with the backend before building UI for it.
- **`filters`** — map of filter key → `{ "value", "matchMode" }` (see cookbook). Since **10.2.0**, multiple keys are combined with **AND** (each becomes its own `Where`).

## Filter cookbook

### Keys

- **Entity property** — must exist on the **entity**, not only on the list DTO. Property names are **case-insensitive** on the server.
- **Named rule** — key is the rule name registered with `AddRule` / `AddRule<T>`; **`matchMode` must be `"rule"`**. Rule names are **case-sensitive** (`CustomFilterExpressionsHandler.GetRule` uses the dictionary key verbatim).

### One constraint per key

BaseCrud accepts **one** `FilterMetadata` object per filter key. Send **one active constraint per column** in the UI (see PrimeNG adapter). Filters whose **`value` is `null`** (cleared PrimeNG filter) are **skipped**. All non-skipped filters are **AND**ed.

### Match modes

| Match mode | Field types | Value |
|---|---|---|
| `equals`, `notEquals` (also `is`, `isNot`) | any | scalar |
| `contains`, `startsWith`, `endsWith` | string | string |
| `lessThan`, `lessThanOrEqual`, `greaterThan`, `greaterThanOrEqual` | number, date | scalar |
| `lt`, `lte`, `gt`, `gte` | number, date | scalar (PrimeNG short aliases; since **10.2.0**) |
| `in`, `notIn` | any | JSON array |
| `dateIs`, `dateIsNot`, `dateBefore`, `dateAfter` | date | **`yyyy-MM-dd`** (whole calendar day; `dateIsNot` also matches **`null`** dates) |
| `before`, `after` (legacy) | date | ISO-8601 instant string (exact point in time) |
| `rule` | — (key is rule name) | `null` for value-less rules, or a JSON object/scalar the rule expects |
| omitted / `null` `matchMode` | any | treated as **`equals`** on the server |

PrimeNG mode strings map through `PrimeNgExtensions.TryConvertToConstraintsEnum`. There is **no** server mapping for PrimeNG’s **`notContains`** or **`between`** (verified: no `NotContains` / `Between` in `PrimeNgExtensions`). Any other unrecognized `matchMode` → **`400`** `validation.datatable.invalid-match-mode`.

### Unsupported PrimeNG modes in the adapter

`toBaseCrudMeta` **drops** column filters whose `matchMode` is `notContains`, `between`, or outside `BASECRUD_COLUMN_MATCH_MODES`, logs a **`console.warn`**, and does **not** send them. The user then sees **unfiltered rows for that column** (other filters still apply) with only a devtools warning — not a `400`. Restrict **`[matchModeOptions]`** so unsupported modes cannot be chosen, and/or show a UI message when you detect a dropped mode in development builds.

```html
<!-- In your component template; [matchModeOptions] must be a component field (templates cannot import module constants). -->
<p-columnFilter
  type="numeric"
  field="price"
  matchMode="gte"
  [matchModeOptions]="priceMatchModes" />
```

```ts
// products-table.component.ts — include only modes listed in BASECRUD_COLUMN_MATCH_MODES (basecrud.ts).
readonly priceMatchModes = [
  { label: '≥', value: 'gte' },
  { label: '≤', value: 'lte' },
  { label: '=', value: 'equals' },
];
```

### Value conversion

The server coerces JSON values to the property type: numbers, numeric strings, ISO date strings, GUID strings, enum **numbers or names**, booleans, arrays for `in` / `notIn`. If coercion fails or the mode does not apply to the type → **`400`** `validation.datatable.invalid-filter-value`.

**Dates:** for `dateIs`, `dateIsNot`, `dateBefore`, `dateAfter`, send the user’s **local calendar day** as `yyyy-MM-dd`. `JSON.stringify(new Date())` uses UTC and can shift the day; use the `toBaseCrudMeta` adapter (or the same `toLocalDay` logic) when PrimeNG gives you a `Date`. For `DateTimeOffset` columns a date-only value is a UTC calendar day; to match a day in another offset, send it with that offset (e.g. `2026-03-05T00:00:00+02:00`).

**Object-valued rules (since 10.2.0):** typed rules deserialize from JSON objects (property names case-insensitive; STJ, `PrimeTableMetaConverter`, Newtonsoft). Example backend:

```csharp
.AddRule<PriceRange>("priceBetween", (p, range) => p.Price >= range.From && p.Price <= range.To);

public sealed class PriceRange
{
    public decimal From { get; set; }
    public decimal To { get; set; }
}
```

`AddRule<TFilterValue>` requires `TFilterValue : new()` — a **public parameterless constructor** on the value type (see `references/customizing.md`).

Send **every** property the rule logic needs. Omitted JSON properties deserialize as **default** (`0`, `false`, `null`) — e.g. `{ "from": 10 }` leaves `to` at `0`, which often matches nothing. **Enum properties inside the object value** must be JSON **numbers**; string enum names are rejected (`FilterValueConverter` uses `JsonSerializer.Deserialize` with `JsonSerializerDefaults.Web` and no `JsonStringEnumConverter`). Top-level scalar filters on entity enums still accept names via separate coercion.

### Datatable validation errors (`400`)

| `errorKey` | Typical cause |
|---|---|
| `validation.datatable.invalid-filter-field` | key is neither an entity property nor a queryable DTO field (and not handled as a rule) |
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

Backend must register `AddRule("onlyMine", …)` (or `inStock`, etc.) — name must match **exactly**.

**Numeric or date range (object rule)**

One column key can hold only **one** constraint. Use a backend rule:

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
| `toBaseCrudMeta(event, extraFilters?)` | Maps `TableLazyLoadEvent` → `PrimeTableMetaData`. Merges `extraFilters` after column filters. Drops unsupported/unknown column modes with `console.warn`. Formats `date*` modes to `yyyy-MM-dd`. Skips PrimeNG’s `global` filter entry in `event.filters`; set `globalFilter` on the returned meta when needed. |
| `BASECRUD_COLUMN_MATCH_MODES` | Allow-list for `[matchModeOptions]`. |
| `rule(value?)` | `{ matchMode: 'rule', value }`; default `value` is `null` for value-less rules. |
| `baseCrudErrors(error)` | Parses `ServiceError[]`; otherwise returns a single generic entry (`http.*`, `client.network-error`, `client.unknown`) so the UI always has something to show. |

**Table layout:** use **`filterDisplay="row"`** so each column contributes at most one constraint. Menu mode with multiple constraints: only the **first non-empty** constraint is kept.

**Global search:** only works when the backend has `IGlobalFilterExpression`. Wire a search box to the table ref (lazy load must run so `globalFilter` reaches the POST body):

```html
<p-table #dt [lazy]="true" (onLazyLoad)="load($event)" …>
```

```html
<input type="search" (input)="dt.filterGlobal($any($event.target).value, 'contains')" />
```

`filterGlobal` triggers `onLazyLoad`; ensure `toBaseCrudMeta` receives `event.globalFilter` (or copy from the table state into the meta you POST).

**In-flight requests:** use `switchMap` (or otherwise cancel the previous HTTP call) so a slower older page cannot overwrite a newer one — see `lazy-table.component.ts.txt`.

**Reset page on toggles:** when a side filter forces `first: 0`, bind **`[first]`** on `p-table` so the paginator UI matches. Do **not** call `Table.reset()` for that — it clears sort/filters and triggers `onLazyLoad` with cleared state.

**Example component:** `templates/frontend/lazy-table.component.ts.txt` + `lazy-table.component.html.txt` — rename `.txt` to `.ts` / `.html`, fix `templateUrl`, wire your API base URL.

- **Angular 17+** — uses `@for` control flow and standalone components.
- **PrimeNG 18+** — table/column-filter templates use **`#header`**, **`#body`**, **`#filter`** (new template refs).
- **PrimeNG 17 and older** — use **`pTemplate="header"`**, **`pTemplate="body"`**, **`pTemplate="filter"`** instead of the `#…` refs.

Types were checked against PrimeNG’s public API names; this repo does not run an Angular build — verify in your app after copying.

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

`baseCrudErrors` also handles a single `ServiceError`, ASP.NET **ProblemDetails** (`title` / `detail`), plain text bodies, and network failures.

- **Translate by `errorKey`** for stable copy; show `errorMessage` as fallback.
- When repeating errors in a list, **`track` by `$index`** (or `errorKey` + `$index`) if keys can repeat.

Suggested user-facing messages for datatable keys:

| `errorKey` | Suggested message |
|---|---|
| `validation.datatable.invalid-filter-field` | That filter is not available on this list. |
| `validation.datatable.invalid-filter-value` | Check the filter value or type. |
| `validation.datatable.invalid-match-mode` | This filter mode is not supported. |
| `validation.datatable.invalid-rule` | That saved filter is not configured on the server. |
| `validation.datatable.invalid-sort-field` | You cannot sort by this column. |
| `validation.datatable.first-number-below-one` | Invalid page offset. |
| `validation.datatable.rows-number-below-one` | Page size must be at least 1. |

On **`500`**, show a generic failure message (`client.unknown` / `http.500` from `baseCrudErrors`) and log details server-side; do not expose stack traces.

## Coordinating with backend agents

- Use only **entity property names or single-value DTO fields** (case-insensitive) and **registered rule names** (case-sensitive) from the backend filter class (`IFilterExpression<TEntity>`, `AddRule` — see `references/customizing.md`).
- Need a new filter shape (range, “only mine”, computed flag) → request a **named rule** with: exact rule name, value type (or value-less), and JSON shape. For object values, the backend uses `AddRule<T>` with a type that has a parameterless constructor.
- Before shipping **global search**, confirm `IGlobalFilterExpression` exists for the entity (fixed in **10.2.0**).
- Align **PATCH** content type and forbidden `/id` paths with backend Newtonsoft JSON Patch setup.

## Verify

1. `POST /api/{Entities}/query` with `{ "first": 0, "rows": 10 }` → table fills; `totalItems` matches.
2. Clear a column filter → request omits that key or sends `null` value → row set widens.
3. Invalid column name → `400` and `validation.datatable.invalid-filter-field` in the UI via `baseCrudErrors`.
4. Authenticated vs anonymous → `401` without token when the API uses the stock `[Authorize]` / `RequireAuthorization()` templates.
5. Numeric column with PrimeNG `gte` → `200` (alias mapped since 10.2.0).
6. `priceBetween` object rule → `200` when `AddRule<PriceRange>` is registered.