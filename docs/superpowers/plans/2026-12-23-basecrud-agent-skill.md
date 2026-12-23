# BaseCrud Agent Skill Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Ship a `skills/basecrud/` agent skill that lets backend and frontend agents in consumer projects use BaseCrud correctly, and fix the PrimeNG filter gaps it documents (release 10.2.0).

**Architecture:** Backend fixes land first in `BaseCrud.PrimeNg` (`PrimeTableMetaData`, `PrimeNgExtensions`), `BaseCrud` (`ExpressionBuilder`, `ErrorKeys`, `IDataTableMetaData`) and `BaseCrud.EntityFrameworkCore` (`HandleGetAllQueryAsync` validation), each test-first in `BaseCrud.Tests`. The skill is a router `SKILL.md` + reference files + `.cs.txt`/`.ts.txt` templates; C# templates are compiled in-memory with Roslyn by a test and validated with `AddBaseCrudService`, and a new GitHub workflow runs `dotnet test`.

**Tech Stack:** .NET 10, C# latest, EF Core 10 (SQLite in tests), xUnit 2, Roslyn (`Microsoft.CodeAnalysis.CSharp`), Angular + PrimeNG (templates only), GitHub Actions.

**Spec:** `docs/superpowers/specs/2026-12-23-basecrud-agent-skill-design.md`

## Global Constraints

- Target framework stays `net10.0`; package version becomes `10.2.0` in `src/Directory.Build.props`.
- New error keys, exact strings: `validation.datatable.invalid-match-mode`, `validation.datatable.invalid-rule`.
- `GetAllAsync` returns `400` + `DataTableValidationServiceError` for: unknown match mode, unknown rule; cleared (null-value) non-rule filters are skipped. Direct `ExpressionBuilder` calls keep throwing.
- Public API stays source-compatible: `PrimeNgExtensions.ConvertToConstraintsEnum(string)` still exists and still returns `Equals` for unknown modes; new interface members on `IDataTableMetaData` are default-implemented.
- Skill lives at `skills/basecrud/` (repo root), is not packed into NuGet; templates use `.cs.txt` / `.ts.txt` suffixes.
- Template placeholders: `{{Namespace}}`, `{{Entity}}`, `{{Entities}}`, `{{Key}}`, `{{UserKey}}`, `{{DbContext}}`.
- `SKILL.md` states "Written for BaseCrud 10.2.x".
- Every type/member named in the skill must exist in `src/` (verify with `graphify query` then targeted reads).
- After code changes, run `graphify update .` from the repo root.
- Commit after every task. Commit messages: plain sentence, period at end (matches repo history).

## File Map

| File | Change | Responsibility |
|---|---|---|
| `src/BaseCrud.PrimeNg/PrimeTableMetaData.cs` | Modify | Skip null-value filters, detect JSON null, expose unknown match modes |
| `src/BaseCrud.PrimeNg/PrimeNgExtensions.cs` | Modify | `TryConvertToConstraintsEnum` with `notIn` + `date*` modes |
| `src/BaseCrud/Entities/IDataTableMetaData.cs` | Modify | Default member `UnknownMatchModeFilters` |
| `src/BaseCrud/Expressions/ExpressionOperators.cs` | Modify | `HasRule`, `HasRuleFilter` on `ExpressionBuilder<TEntity>` |
| `src/BaseCrud/Errors/Keys/ErrorKeys.Validation.Datatable.cs` | Modify | Two new keys |
| `src/BaseCrud.EntityFrameworkCore/BaseCrudProtectedMethods.cs` | Modify | Validate match modes and rules in `HandleGetAllQueryAsync` |
| `src/BaseCrud.Tests/TestModel.cs` | Modify | Seed dates, `TranslationFilters` rules, one-time filter registration |
| `src/BaseCrud.Tests/ExpressionBuilderFieldNameTests.cs` | Modify | Use shared registration |
| `src/BaseCrud.Tests/GetAllFilterValueTests.cs` | Modify | Tests for all backend fixes |
| `src/BaseCrud.Tests/AssemblyInfo.cs` | Create | Disable test parallelization (static registries) |
| `src/BaseCrud.Tests/SkillTemplateTests.cs` | Create | Roslyn compile + startup validation of C# templates |
| `src/BaseCrud.Tests/BaseCrud.Tests.csproj` | Modify | Roslyn package, ASP.NET Core framework reference |
| `.github/workflows/tests.yml` | Create | Run `dotnet test` on push/PR |
| `skills/basecrud/SKILL.md` | Create | Router |
| `skills/basecrud/references/*.md` (7 files) | Create | Task guides |
| `skills/basecrud/templates/*.cs.txt` (8 files) | Create | Backend templates |
| `skills/basecrud/templates/frontend/*.txt` (3 files) | Create | Angular/PrimeNG templates |
| `docs/docs/ai-agents.md`, `docs/docs/toc.yml`, `README.md`, `CHANGELOG.md`, `src/Directory.Build.props` | Create/Modify | Release + discoverability |

---

### Task 1: Skip cleared filters and treat JSON `null` as null

**Files:**
- Modify: `src/BaseCrud.PrimeNg/PrimeTableMetaData.cs`
- Modify: `src/BaseCrud.Tests/TestModel.cs`
- Modify: `src/BaseCrud.Tests/ExpressionBuilderFieldNameTests.cs:7-12`
- Modify: `src/BaseCrud.Tests/GetAllFilterValueTests.cs`

**Interfaces:**
- Produces: `TranslationFilters` (rules `"ranked"` value-less, `"minRank"` with `int`), `CustomFilters.EnsureRegistered()` (test helper), private `PrimeTableMetaData.ActivePropertyFilters` and `IsNullValue(object?)` used by Task 2.

- [ ] **Step 1: Add shared test infrastructure in `TestModel.cs`**

Add after the `UserFilters` class:

```csharp
/// <summary>Named rules used by GetAll rule tests.</summary>
public sealed class TranslationFilters : IFilterExpression<Translation>
{
    public Func<FilterExpressions<Translation>, FilterExpressions<Translation>> FilterExpressions
        => filters => filters
            .AddRule("ranked", t => t.Rank != null)
            .AddRule<int>("minRank", (t, min) => t.Rank >= min);
}

/// <summary>
/// Custom filters live in static registries that throw when an assembly is scanned twice,
/// so every test class registers through this single entry point.
/// </summary>
internal static class CustomFilters
{
    private static readonly Lazy<bool> Registered = new(() =>
    {
        BaseCrudEntry.AddBaseCrudCore(
            [typeof(UserFilters).Assembly],
            new BaseCrudServiceOptions { Assemblies = [typeof(UserFilters).Assembly] });

        return true;
    });

    public static void EnsureRegistered() => _ = Registered.Value;
}
```

In `TranslationDb`'s constructor, add as the first line:

```csharp
        CustomFilters.EnsureRegistered();
```

Replace the seed `AddRange` in `TranslationDb` with (adds `CreatedDate`, used by Task 2):

```csharp
        Context.Translations.AddRange(
            new Translation { Key = "beta", LanguageId = 1, Rank = 1, CreatedDate = new DateTime(2026, 1, 1) },
            new Translation { Key = "alpha", LanguageId = 2, CreatedDate = new DateTime(2026, 2, 1) },
            new Translation { Key = "gamma", LanguageId = 1, Rank = 3, CreatedDate = new DateTime(2026, 3, 1) },
            new Translation { Key = "abc", LanguageId = 2, Rank = 2, CreatedDate = new DateTime(2026, 4, 1) });
```

- [ ] **Step 2: Point `ExpressionBuilderFieldNameTests` at the shared registration**

Replace its static constructor body:

```csharp
    static ExpressionBuilderFieldNameTests()
    {
        CustomFilters.EnsureRegistered();
    }
```

- [ ] **Step 3: Write the failing tests** — append to `GetAllFilterValueTests`:

```csharp
    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task Cleared_filter_with_null_value_is_ignored(string deserializer)
    {
        Assert.Equal(["abc", "alpha", "beta", "gamma"],
            await KeysAsync(deserializer, """ "key": { "value": null, "matchMode": "contains" } """));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task Rule_without_value_is_applied(string deserializer)
    {
        Assert.Equal(["abc", "beta", "gamma"],
            await KeysAsync(deserializer, """ "ranked": { "value": null, "matchMode": "rule" } """));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task Rule_with_value_is_applied(string deserializer)
    {
        Assert.Equal(["abc", "gamma"],
            await KeysAsync(deserializer, """ "minRank": { "value": 2, "matchMode": "rule" } """));
    }
```

- [ ] **Step 4: Run tests to verify they fail**

Run: `dotnet test src/BaseCrud.Tests --filter "FullyQualifiedName~GetAllFilterValueTests"`
Expected: FAIL — `Cleared_filter_with_null_value_is_ignored` throws `ArgumentNullException` (newtonsoft, stj-prime-converter); `Rule_without_value_is_applied` fails for `stj` with `InvalidOperationException` ("Rule filter with the name ranked not defined"). `Rule_with_value_is_applied` may already pass.

- [ ] **Step 5: Implement in `PrimeTableMetaData.cs`**

Replace the `FilterExpressionMetaData`, `Rules` and `RuleFilters` properties with:

```csharp
    [JsonIgnore]
    public IEnumerable<FilterExpressionMetaData> FilterExpressionMetaData =>
        ActivePropertyFilters.Select(filter => new FilterExpressionMetaData(filter.Key,
            PrimeNgExtensions.ConvertToConstraintsEnum(filter.Value.MatchMode!), filter.Value.Value!));
```

```csharp
    [JsonIgnore]
    public IEnumerable<string> Rules =>
        Filters
            .Where(x => x.Value is { MatchMode: RuleIdentifierName } && IsNullValue(x.Value.Value))
            .Select(x => x.Key);

    [JsonIgnore]
    public IEnumerable<(string, object)> RuleFilters =>
        Filters
            .Where(x => x.Value is { MatchMode: RuleIdentifierName } && !IsNullValue(x.Value.Value))
            .Select(x => (x.Key, x.Value.Value!));
```

Add above `RuleIdentifierName`:

```csharp
    /// <summary>Property filters that carry a value; a null value is how PrimeNG reports a cleared filter.</summary>
    private IEnumerable<KeyValuePair<string, FilterMetadata>> ActivePropertyFilters =>
        Filters.Where(f => f.Value is not null
                           && f.Value.MatchMode != RuleIdentifierName
                           && !IsNullValue(f.Value.Value));

    private static bool IsNullValue(object? value)
        => value is null or JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined };
```

- [ ] **Step 6: Run the whole test project**

Run: `dotnet test src/BaseCrud.Tests`
Expected: PASS (all existing tests plus the 3 new theories × 3 deserializers).

- [ ] **Step 7: Commit**

```bash
git add src/BaseCrud.PrimeNg/PrimeTableMetaData.cs src/BaseCrud.Tests
git commit -m "Skip cleared PrimeNG filters and treat JSON null rule values as value-less rules."
```

---

### Task 2: Map `notIn` and PrimeNG date match modes; reject unknown match modes

**Files:**
- Modify: `src/BaseCrud.PrimeNg/PrimeNgExtensions.cs`
- Modify: `src/BaseCrud.PrimeNg/PrimeTableMetaData.cs`
- Modify: `src/BaseCrud/Entities/IDataTableMetaData.cs`
- Modify: `src/BaseCrud/Errors/Keys/ErrorKeys.Validation.Datatable.cs`
- Modify: `src/BaseCrud.EntityFrameworkCore/BaseCrudProtectedMethods.cs:56-70` (inside `HandleGetAllQueryAsync<TResult>`)
- Test: `src/BaseCrud.Tests/GetAllFilterValueTests.cs`

**Interfaces:**
- Consumes: `PrimeTableMetaData.ActivePropertyFilters` (Task 1).
- Produces: `PrimeNgExtensions.TryConvertToConstraintsEnum(string? matchMode, out ExpressionConstraintsEnum? constraint) : bool`; `IDataTableMetaData.UnknownMatchModeFilters : IEnumerable<(string Field, string MatchMode)>`; `ErrorKeys.Validation.Datatable.InvalidMatchMode`.

- [ ] **Step 1: Write the failing tests** — append to `GetAllFilterValueTests`:

```csharp
    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task NotIn_filter_excludes_listed_values(string deserializer)
    {
        Assert.Equal(["abc", "alpha"],
            await KeysAsync(deserializer, """ "languageId": { "value": [1], "matchMode": "notIn" } """));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task PrimeNg_date_match_modes(string deserializer)
    {
        Assert.Equal(["gamma"],
            await KeysAsync(deserializer, """ "createdDate": { "value": "2026-03-01T00:00:00", "matchMode": "dateIs" } """));
        Assert.Equal(["abc", "alpha", "beta"],
            await KeysAsync(deserializer, """ "createdDate": { "value": "2026-03-01T00:00:00", "matchMode": "dateIsNot" } """));
        Assert.Equal(["alpha", "beta"],
            await KeysAsync(deserializer, """ "createdDate": { "value": "2026-02-15T00:00:00", "matchMode": "dateBefore" } """));
        Assert.Equal(["abc", "gamma"],
            await KeysAsync(deserializer, """ "createdDate": { "value": "2026-02-15T00:00:00", "matchMode": "dateAfter" } """));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task Missing_match_mode_means_equals(string deserializer)
    {
        Assert.Equal(["beta", "gamma"],
            await KeysAsync(deserializer, """ "languageId": { "value": 1 } """));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task Unknown_match_mode_returns_bad_request(string deserializer)
    {
        var result = await _db.Service.GetAllAsync(
            Parse(deserializer, """ "key": { "value": "a", "matchMode": "fuzzy" } """), null);

        Assert.Equal(400, result.StatusCode);
        Assert.Equal("validation.datatable.invalid-match-mode", Assert.Single(result.Errors).ErrorKey);
    }
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test src/BaseCrud.Tests --filter "FullyQualifiedName~GetAllFilterValueTests"`
Expected: FAIL — `NotIn_filter_excludes_listed_values` and the `dateIsNot`/`dateBefore`/`dateAfter` assertions fail because those modes currently run as `equals` (`notIn` with an array then returns 400 `invalid-filter-value`, so `KeysAsync`'s success assertion fails); `Unknown_match_mode_returns_bad_request` gets 200. `Missing_match_mode_means_equals` may already pass.

- [ ] **Step 3: Add the error key** — in `ErrorKeys.Validation.Datatable`, after `InvalidFilterValue`:

```csharp

            public const string InvalidMatchMode = DtPrefix + "invalid-match-mode";
```

- [ ] **Step 4: Add the default interface member** — `src/BaseCrud/Entities/IDataTableMetaData.cs`, add inside the interface after `RuleFilters`:

```csharp

    /// <summary>Filters whose match mode is not recognized, as field name and match mode.</summary>
    IEnumerable<(string Field, string MatchMode)> UnknownMatchModeFilters => [];
```

- [ ] **Step 5: Replace `PrimeNgExtensions.cs` body**

```csharp
using System.Diagnostics.CodeAnalysis;
using BaseCrud.Expressions;

namespace BaseCrud.PrimeNg;

public class PrimeNgExtensions
{
    /// <summary>Unknown match modes fall back to <see cref="ExpressionConstraintsEnum.Equals"/>.</summary>
    public static ExpressionConstraintsEnum ConvertToConstraintsEnum(string constraint)
        => TryConvertToConstraintsEnum(constraint, out ExpressionConstraintsEnum? result)
            ? result
            : ExpressionConstraintsEnum.Equals;

    /// <summary>
    /// Maps a PrimeNG match mode to a constraint. A missing (null) match mode means equals;
    /// an unrecognized one returns <see langword="false"/>.
    /// </summary>
    public static bool TryConvertToConstraintsEnum(
        string? matchMode,
        [NotNullWhen(true)] out ExpressionConstraintsEnum? constraint)
    {
        constraint = matchMode switch
        {
            null or "equals" or "is" or "dateIs" => ExpressionConstraintsEnum.Equals,
            "notEquals" or "isNot" or "dateIsNot" => ExpressionConstraintsEnum.NotEquals,
            "startsWith" => ExpressionConstraintsEnum.StartsWith,
            "contains" => ExpressionConstraintsEnum.Contains,
            "endsWith" => ExpressionConstraintsEnum.EndsWith,
            "in" => ExpressionConstraintsEnum.In,
            "notIn" => ExpressionConstraintsEnum.NotIn,
            "lessThan" => ExpressionConstraintsEnum.LessThan,
            "lessThanOrEqual" => ExpressionConstraintsEnum.LessThanOrEqual,
            "greaterThan" => ExpressionConstraintsEnum.GreaterThan,
            "greaterThanOrEqual" => ExpressionConstraintsEnum.GreaterThanOrEqual,
            "after" or "dateAfter" => ExpressionConstraintsEnum.After,
            "before" or "dateBefore" => ExpressionConstraintsEnum.Before,
            _ => null
        };

        return constraint is not null;
    }
}
```

- [ ] **Step 6: Use it in `PrimeTableMetaData.cs`**

Add `using BaseCrud.Expressions;` to the usings. Replace `FilterExpressionMetaData` (from Task 1) and add `UnknownMatchModeFilters`:

```csharp
    [JsonIgnore]
    public IEnumerable<FilterExpressionMetaData> FilterExpressionMetaData
    {
        get
        {
            foreach ((string field, FilterMetadata filter) in ActivePropertyFilters)
            {
                if (PrimeNgExtensions.TryConvertToConstraintsEnum(filter.MatchMode, out ExpressionConstraintsEnum? constraint))
                    yield return new FilterExpressionMetaData(field, constraint, filter.Value);
            }
        }
    }

    [JsonIgnore]
    public IEnumerable<(string Field, string MatchMode)> UnknownMatchModeFilters =>
        ActivePropertyFilters
            .Where(f => !PrimeNgExtensions.TryConvertToConstraintsEnum(f.Value.MatchMode, out _))
            .Select(f => (f.Key, f.Value.MatchMode!));
```

- [ ] **Step 7: Validate in `HandleGetAllQueryAsync<TResult>`** — insert directly before the `foreach (SortingExpressionMetaData sort ...)` loop:

```csharp
        foreach ((string field, string matchMode) in dataTableMeta.UnknownMatchModeFilters)
        {
            return BadRequest(
                new DataTableValidationServiceError(
                    $"Unknown match mode '{matchMode}' for filter '{field}'",
                    ErrorKey: ErrorKeys.Validation.Datatable.InvalidMatchMode)
            );
        }
```

- [ ] **Step 8: Run the whole test project**

Run: `dotnet test src/BaseCrud.Tests`
Expected: PASS.

- [ ] **Step 9: Commit**

```bash
git add src/BaseCrud src/BaseCrud.PrimeNg src/BaseCrud.EntityFrameworkCore src/BaseCrud.Tests
git commit -m "Map notIn and PrimeNG date match modes, and return 400 for unknown match modes."
```

---

### Task 3: Return 400 for unknown rules

**Files:**
- Modify: `src/BaseCrud/Expressions/ExpressionOperators.cs` (class `ExpressionBuilder<TEntity>`)
- Modify: `src/BaseCrud/Errors/Keys/ErrorKeys.Validation.Datatable.cs`
- Modify: `src/BaseCrud.EntityFrameworkCore/BaseCrudProtectedMethods.cs` (inside `HandleGetAllQueryAsync<TResult>`)
- Test: `src/BaseCrud.Tests/GetAllFilterValueTests.cs`

**Interfaces:**
- Consumes: `TranslationFilters` rules `"ranked"`, `"minRank"` (Task 1).
- Produces: `ExpressionBuilder<TEntity>.HasRule(string) : bool`, `ExpressionBuilder<TEntity>.HasRuleFilter(string) : bool`, `ErrorKeys.Validation.Datatable.InvalidRule`.

- [ ] **Step 1: Write the failing tests** — append to `GetAllFilterValueTests`:

```csharp
    [Theory]
    [InlineData(""" "nope": { "value": null, "matchMode": "rule" } """)]
    [InlineData(""" "nope": { "value": 1, "matchMode": "rule" } """)]
    [InlineData(""" "ranked": { "value": 1, "matchMode": "rule" } """)]
    [InlineData(""" "minRank": { "value": null, "matchMode": "rule" } """)]
    public async Task Unknown_rule_returns_bad_request(string filters)
    {
        foreach (string deserializer in new[] { "newtonsoft", "stj", "stj-prime-converter" })
        {
            var result = await _db.Service.GetAllAsync(Parse(deserializer, filters), null);

            Assert.Equal(400, result.StatusCode);
            Assert.Equal("validation.datatable.invalid-rule", Assert.Single(result.Errors).ErrorKey);
        }
    }

    [Fact]
    public async Task Rule_value_that_can_not_be_converted_returns_bad_request()
    {
        var result = await _db.Service.GetAllAsync(
            Parse("stj", """ "minRank": { "value": "x", "matchMode": "rule" } """), null);

        Assert.Equal(400, result.StatusCode);
        Assert.Equal("validation.datatable.invalid-filter-value", Assert.Single(result.Errors).ErrorKey);
    }
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test src/BaseCrud.Tests --filter "FullyQualifiedName~GetAllFilterValueTests.Unknown_rule"`
Expected: FAIL with `System.InvalidOperationException : Rule with the name nope not defined ...`.

- [ ] **Step 3: Add the error key** — after `InvalidMatchMode`:

```csharp

            public const string InvalidRule = DtPrefix + "invalid-rule";
```

- [ ] **Step 4: Add lookups to `ExpressionBuilder<TEntity>`** — after `TryResolveProperty`:

```csharp
    /// <summary>Whether a value-less rule named <paramref name="ruleName"/> is registered for <typeparamref name="TEntity"/>.</summary>
    public bool HasRule(string ruleName)
        => CustomFilterExpressionsHandler.GetRule(_entityType, ruleName) is not null;

    /// <summary>Whether a rule taking a filter value named <paramref name="ruleName"/> is registered for <typeparamref name="TEntity"/>.</summary>
    public bool HasRuleFilter(string ruleName)
        => CustomFilterExpressionsHandler.GetTypedRule(_entityType, ruleName) is not null;
```

- [ ] **Step 5: Validate in `HandleGetAllQueryAsync<TResult>`** — insert directly after the `foreach (FilterExpressionMetaData filter ...)` loop:

```csharp
        foreach (string rule in dataTableMeta.Rules)
        {
            if (!ExpressionBuilder.HasRule(rule))
                return BadRequest(
                    new DataTableValidationServiceError(
                        $"Unknown rule '{rule}'",
                        ErrorKey: ErrorKeys.Validation.Datatable.InvalidRule)
                );
        }

        foreach ((string rule, object _) in dataTableMeta.RuleFilters)
        {
            if (!ExpressionBuilder.HasRuleFilter(rule))
                return BadRequest(
                    new DataTableValidationServiceError(
                        $"Unknown rule '{rule}' for a rule with a value",
                        ErrorKey: ErrorKeys.Validation.Datatable.InvalidRule)
                );
        }
```

- [ ] **Step 6: Run the whole test project**

Run: `dotnet test src/BaseCrud.Tests`
Expected: PASS.

- [ ] **Step 7: Commit**

```bash
git add src/BaseCrud src/BaseCrud.EntityFrameworkCore src/BaseCrud.Tests
git commit -m "Return 400 with invalid-rule for unknown GetAll rules."
```

---

### Task 4: Release 10.2.0 and CI test workflow

**Files:**
- Modify: `src/Directory.Build.props` (`<Version>`)
- Modify: `CHANGELOG.md`
- Create: `.github/workflows/tests.yml`

- [ ] **Step 1: Bump version** — in `src/Directory.Build.props` change `<Version>10.1.0</Version>` to `<Version>10.2.0</Version>`.

- [ ] **Step 2: Add the changelog entry** — insert below `# Changelog`:

```markdown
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
- Fixed: global search (`globalFilter` with an `IGlobalFilterExpression<TEntity>`) was never applied
  because of a broken type lookup. It now uses the `IGlobalFilterExpression<TEntity, TKey>` for the
  service's entity, found in the entity's assembly (one non-abstract class with a parameterless
  constructor per entity). Existing global filter classes now take effect.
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
  Send date values as `yyyy-MM-dd` (local day) to avoid a UTC day shift.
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
```

- [ ] **Step 3: Create `.github/workflows/tests.yml`**

```yaml
name: Tests
on:
  workflow_dispatch:
  pull_request:
  push:
    branches:
      - master
      - 'releases/*'

jobs:
  test:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4
      - uses: actions/setup-dotnet@v4
        with:
          dotnet-version: '10.0.x'
      - name: Test
        run: dotnet test src/BaseCrud.slnx -c Release
```

- [ ] **Step 4: Verify the solution builds and tests pass in Release**

Run: `dotnet test src/BaseCrud.slnx -c Release`
Expected: build succeeds, all tests PASS.

- [ ] **Step 5: Commit**

```bash
git add src/Directory.Build.props CHANGELOG.md .github/workflows/tests.yml
git commit -m "Release 10.2.0 and run tests in CI."
```

---

### Task 5: C# templates with a Roslyn compile test

**Files:**
- Modify: `src/BaseCrud.Tests/BaseCrud.Tests.csproj`
- Create: `src/BaseCrud.Tests/AssemblyInfo.cs`
- Create: `src/BaseCrud.Tests/SkillTemplateTests.cs`
- Create: `skills/basecrud/templates/Entity.cs.txt`, `Dtos.cs.txt`, `DtoMappings.cs.txt`, `IService.cs.txt`, `Service.cs.txt`, `UserProfile.cs.txt`, `ServiceResultHttpExtensions.cs.txt`, `Controller.cs.txt`, `MinimalApiEndpoints.cs.txt`

**Interfaces:**
- Produces (used by reference docs in Tasks 6–8): types `{{Entity}}`, `{{Entity}}Dto`, `{{Entity}}DetailsDto`, `{{Entity}}Mappings`, `I{{Entity}}Service`, `{{Entity}}Service`, `CurrentUser` (with `static CurrentUser? From(ClaimsPrincipal)`), `ServiceResultHttpExtensions` (`ToActionResult()`, `ToHttpResult()` for `ServiceResult` and `ServiceResult<T>`), `{{Entities}}Controller`, `{{Entity}}Endpoints.Map{{Entities}}Endpoints(this IEndpointRouteBuilder)`.
- Routes (both styles): `POST /api/{{Entities}}/query`, `GET /api/{{Entities}}/{id}`, `POST /api/{{Entities}}`, `PUT /api/{{Entities}}/{id}`, `PATCH /api/{{Entities}}/{id}`, `DELETE /api/{{Entities}}/{id}`.

- [ ] **Step 1: Add test dependencies**

Run: `dotnet add src/BaseCrud.Tests package Microsoft.CodeAnalysis.CSharp`

Then add to `BaseCrud.Tests.csproj` inside a new `<ItemGroup>`:

```xml
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
  </ItemGroup>
```

- [ ] **Step 2: Create `src/BaseCrud.Tests/AssemblyInfo.cs`**

```csharp
// BaseCrud keeps custom filters and options in static registries that are not thread-safe.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
```

- [ ] **Step 3: Write the failing test** — `src/BaseCrud.Tests/SkillTemplateTests.cs`:

```csharp
using System.Reflection;
using BaseCrud.Abstractions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.DependencyInjection;

namespace BaseCrud.Tests;

/// <summary>Compiles skills/basecrud/templates/*.cs.txt the way a consumer web project would.</summary>
public class SkillTemplateTests
{
    // Mirrors the implicit usings of Microsoft.NET.Sdk.Web projects.
    private const string ImplicitUsings = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Net.Http;
        global using System.Net.Http.Json;
        global using System.Threading;
        global using System.Threading.Tasks;
        global using Microsoft.AspNetCore.Builder;
        global using Microsoft.AspNetCore.Hosting;
        global using Microsoft.AspNetCore.Http;
        global using Microsoft.AspNetCore.Routing;
        global using Microsoft.Extensions.Configuration;
        global using Microsoft.Extensions.DependencyInjection;
        global using Microsoft.Extensions.Hosting;
        global using Microsoft.Extensions.Logging;
        """;

    private const string DbContextSource = """
        using Microsoft.EntityFrameworkCore;

        namespace Sample;

        public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
        {
            public DbSet<Product> Products => Set<Product>();
        }
        """;

    public static TheoryData<string> Keys => ["int", "Guid"];

    [Theory]
    [MemberData(nameof(Keys))]
    public void Templates_compile_and_pass_startup_mapping_validation(string key)
    {
        Assembly assembly = Compile(key);

        var services = new ServiceCollection();
        services.AddBaseCrudService(new BaseCrudServiceOptions { Assemblies = [assembly] });

        Assert.Contains(services, d => d.ServiceType.Name == "IProductService"
                                       && d.ImplementationType?.Name == "ProductService");
    }

    private static Assembly Compile(string key)
    {
        string templates = Path.Combine(FindRepoRoot(), "skills", "basecrud", "templates");

        IEnumerable<string> sources = Directory.GetFiles(templates, "*.cs.txt")
            .Select(path => Render(File.ReadAllText(path), key))
            .Append(DbContextSource)
            .Append(ImplicitUsings);

        var parseOptions = new CSharpParseOptions(LanguageVersion.Latest);

        CSharpCompilation compilation = CSharpCompilation.Create(
            $"SkillTemplates_{key}",
            sources.Select(source => CSharpSyntaxTree.ParseText(source, parseOptions)),
            References(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));

        using var stream = new MemoryStream();
        var emitted = compilation.Emit(stream);

        Assert.True(emitted.Success, string.Join(Environment.NewLine,
            emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));

        return Assembly.Load(stream.ToArray());
    }

    private static string Render(string template, string key) => template
        .Replace("{{Namespace}}", "Sample")
        .Replace("{{Entities}}", "Products")
        .Replace("{{Entity}}", "Product")
        .Replace("{{Key}}", key)
        .Replace("{{UserKey}}", "int")
        .Replace("{{DbContext}}", "AppDbContext");

    private static IEnumerable<MetadataReference> References()
    {
        IEnumerable<string> platform = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator);

        IEnumerable<string> loaded = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && a.Location.Length > 0)
            .Select(a => a.Location);

        return platform.Concat(loaded)
            .DistinctBy(Path.GetFileName)
            .Select(path => MetadataReference.CreateFromFile(path));
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "skills", "basecrud")))
                return dir.FullName;
        }

        throw new DirectoryNotFoundException("skills/basecrud not found above " + AppContext.BaseDirectory);
    }
}
```

- [ ] **Step 4: Run test to verify it fails**

Run: `dotnet test src/BaseCrud.Tests --filter "FullyQualifiedName~SkillTemplateTests"`
Expected: FAIL with `DirectoryNotFoundException: skills/basecrud not found ...`.

- [ ] **Step 5: Create `skills/basecrud/templates/Entity.cs.txt`**

```csharp
using BaseCrud.Abstractions.Entities;

namespace {{Namespace}};

public class {{Entity}} : EntityBase<{{Key}}>
{
    public string Name { get; set; } = "";

    public decimal Price { get; set; }

    public string? Description { get; set; }
}
```

- [ ] **Step 6: Create `skills/basecrud/templates/Dtos.cs.txt`**

```csharp
using BaseCrud.Entities;

namespace {{Namespace}};

/// <summary>List / data-table shape.</summary>
public class {{Entity}}Dto : IDataTransferObject<{{Entity}}, {{Key}}>
{
    public {{Key}} Id { get; set; }

    public string Name { get; set; } = "";

    public decimal Price { get; set; }
}

/// <summary>Details shape; also used for insert and update bodies.</summary>
public class {{Entity}}DetailsDto : IDataTransferObject<{{Entity}}, {{Key}}>
{
    public {{Key}} Id { get; set; }

    public string Name { get; set; } = "";

    public decimal Price { get; set; }

    public string? Description { get; set; }
}
```

- [ ] **Step 7: Create `skills/basecrud/templates/DtoMappings.cs.txt`**

```csharp
using System.Linq.Expressions;
using BaseCrud.Abstractions.Expressions;

namespace {{Namespace}};

public sealed class {{Entity}}Mappings :
    IDtoMapping<{{Entity}}, {{Entity}}Dto, {{Key}}>,
    IDtoMapping<{{Entity}}, {{Entity}}DetailsDto, {{Key}}>
{
    // SelectExpression runs inside EF queries: only EF-translatable members.
    Expression<Func<{{Entity}}, {{Entity}}Dto>> IDtoMapping<{{Entity}}, {{Entity}}Dto, {{Key}}>.SelectExpression =>
        entity => new {{Entity}}Dto
        {
            Id = entity.Id,
            Name = entity.Name,
            Price = entity.Price
        };

    Expression<Func<{{Entity}}Dto, {{Entity}}>> IDtoMapping<{{Entity}}, {{Entity}}Dto, {{Key}}>.InsertMappingToEntity =>
        dto => new {{Entity}}
        {
            Name = dto.Name,
            Price = dto.Price
        };

    // Carry over everything the DTO does not own, or the update wipes it.
    Expression<Func<{{Entity}}, {{Entity}}Dto, {{Entity}}>> IDtoMapping<{{Entity}}, {{Entity}}Dto, {{Key}}>.UpdateMappingToEntity =>
        (entity, dto) => new {{Entity}}
        {
            Id = entity.Id,
            Active = entity.Active,
            CreatedBy = entity.CreatedBy,
            CreatedDate = entity.CreatedDate,
            LastModifiedBy = entity.LastModifiedBy,
            LastModifiedDate = entity.LastModifiedDate,
            Name = dto.Name,
            Price = dto.Price,
            Description = entity.Description
        };

    Expression<Func<{{Entity}}, {{Entity}}DetailsDto>> IDtoMapping<{{Entity}}, {{Entity}}DetailsDto, {{Key}}>.SelectExpression =>
        entity => new {{Entity}}DetailsDto
        {
            Id = entity.Id,
            Name = entity.Name,
            Price = entity.Price,
            Description = entity.Description
        };

    Expression<Func<{{Entity}}DetailsDto, {{Entity}}>> IDtoMapping<{{Entity}}, {{Entity}}DetailsDto, {{Key}}>.InsertMappingToEntity =>
        dto => new {{Entity}}
        {
            Name = dto.Name,
            Price = dto.Price,
            Description = dto.Description
        };

    Expression<Func<{{Entity}}, {{Entity}}DetailsDto, {{Entity}}>> IDtoMapping<{{Entity}}, {{Entity}}DetailsDto, {{Key}}>.UpdateMappingToEntity =>
        (entity, dto) => new {{Entity}}
        {
            Id = entity.Id,
            Active = entity.Active,
            CreatedBy = entity.CreatedBy,
            CreatedDate = entity.CreatedDate,
            LastModifiedBy = entity.LastModifiedBy,
            LastModifiedDate = entity.LastModifiedDate,
            Name = dto.Name,
            Price = dto.Price,
            Description = dto.Description
        };
}
```

- [ ] **Step 8: Create `skills/basecrud/templates/IService.cs.txt`**

```csharp
using BaseCrud.EntityFrameworkCore.Services;

namespace {{Namespace}};

// Registered in DI automatically by AddBaseCrudService; do not register it yourself.
public interface I{{Entity}}Service
    : IEfCrudService<{{Entity}}, {{Entity}}Dto, {{Entity}}DetailsDto, {{Key}}, {{UserKey}}>;
```

- [ ] **Step 9: Create `skills/basecrud/templates/Service.cs.txt`**

```csharp
using BaseCrud.Abstractions.Mapping;
using BaseCrud.EntityFrameworkCore;

namespace {{Namespace}};

public class {{Entity}}Service({{DbContext}} dbContext, IDtoMappingRegistry mappingRegistry)
    : BaseCrudService<{{Entity}}, {{Entity}}Dto, {{Entity}}DetailsDto, {{Key}}, {{UserKey}}>(dbContext, mappingRegistry),
      I{{Entity}}Service;
```

- [ ] **Step 10: Create `skills/basecrud/templates/UserProfile.cs.txt`**

```csharp
using System.Security.Claims;
using BaseCrud.Abstractions.Entities;

namespace {{Namespace}};

public sealed class CurrentUser : IUserProfile<{{UserKey}}>
{
    public {{UserKey}} Id { get; set; }

    public string? UserName { get; set; }

    public string? Fullname { get; set; }

    /// <summary>Returns <see langword="null"/> for anonymous requests; BaseCrud accepts a null profile.</summary>
    public static CurrentUser? From(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true)
            return null;

        string? id = principal.FindFirstValue(ClaimTypes.NameIdentifier);

        return new CurrentUser
        {
            Id = id is not null && {{UserKey}}.TryParse(id, out {{UserKey}} parsed) ? parsed : default,
            UserName = principal.FindFirstValue(ClaimTypes.Name),
            Fullname = principal.FindFirstValue("name")
        };
    }
}
```

- [ ] **Step 11: Create `skills/basecrud/templates/ServiceResultHttpExtensions.cs.txt`**

```csharp
using BaseCrud.ServiceResults;
using Microsoft.AspNetCore.Mvc;

namespace {{Namespace}};

public static class ServiceResultHttpExtensions
{
    public static IActionResult ToActionResult<T>(this ServiceResult<T> result)
    {
        if (!result.TryGetResult(out T? value))
            return new ObjectResult(result.Errors) { StatusCode = result.StatusCode };

        return value is null
            ? new NoContentResult()
            : new ObjectResult(value) { StatusCode = result.StatusCode };
    }

    public static IActionResult ToActionResult(this ServiceResult result)
        => result.IsSuccess
            ? new StatusCodeResult(result.StatusCode)
            : new ObjectResult(result.Errors) { StatusCode = result.StatusCode };

    public static IResult ToHttpResult<T>(this ServiceResult<T> result)
    {
        if (!result.TryGetResult(out T? value))
            return Results.Json(result.Errors, statusCode: result.StatusCode);

        return value is null
            ? Results.NoContent()
            : Results.Json(value, statusCode: result.StatusCode);
    }

    public static IResult ToHttpResult(this ServiceResult result)
        => result.IsSuccess
            ? Results.StatusCode(result.StatusCode)
            : Results.Json(result.Errors, statusCode: result.StatusCode);
}
```

- [ ] **Step 12: Create `skills/basecrud/templates/Controller.cs.txt`**

```csharp
using BaseCrud.Abstractions.Entities;
using BaseCrud.PrimeNg;
using Microsoft.AspNetCore.JsonPatch;
using Microsoft.AspNetCore.Mvc;

namespace {{Namespace}};

[ApiController]
[Route("api/[controller]")]
public class {{Entities}}Controller(I{{Entity}}Service service) : ControllerBase
{
    private IUserProfile<{{UserKey}}>? UserProfile => CurrentUser.From(User);

    [HttpPost("query")]
    public async Task<IActionResult> GetAll([FromBody] PrimeTableMetaData meta, CancellationToken ct)
        => (await service.GetAllAsync(meta, UserProfile, cancellationToken: ct)).ToActionResult();

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById({{Key}} id, CancellationToken ct)
        => (await service.GetByIdAsync(id, UserProfile, cancellationToken: ct)).ToActionResult();

    [HttpPost]
    public async Task<IActionResult> Insert([FromBody] {{Entity}}DetailsDto dto, CancellationToken ct)
        => (await service.InsertAsync(dto, UserProfile, ct)).ToActionResult();

    [HttpPut("{id}")]
    public async Task<IActionResult> Update({{Key}} id, [FromBody] {{Entity}}DetailsDto dto, CancellationToken ct)
    {
        dto.Id = id;

        return (await service.UpdateAsync(dto, UserProfile, ct)).ToActionResult();
    }

    // JsonPatchDocument is Newtonsoft-based: requires AddControllers().AddNewtonsoftJson().
    [HttpPatch("{id}")]
    public async Task<IActionResult> Patch({{Key}} id, [FromBody] JsonPatchDocument<{{Entity}}DetailsDto> patch, CancellationToken ct)
        => (await service.PatchUpdateAsync(id, patch, UserProfile, ct)).ToActionResult();

    [HttpDelete("{id}")]
    public async Task<IActionResult> Deactivate({{Key}} id, CancellationToken ct)
        => (await service.DeactivateByIdAsync(id, UserProfile, cancellationToken: ct)).ToActionResult();
}
```

- [ ] **Step 13: Create `skills/basecrud/templates/MinimalApiEndpoints.cs.txt`**

```csharp
using System.Security.Claims;
using BaseCrud.PrimeNg;
using Microsoft.AspNetCore.JsonPatch;
using Newtonsoft.Json;

namespace {{Namespace}};

public static class {{Entity}}Endpoints
{
    public static RouteGroupBuilder Map{{Entities}}Endpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/{{Entities}}");

        group.MapPost("/query", async (PrimeTableMetaData meta, I{{Entity}}Service service, ClaimsPrincipal user, CancellationToken ct) =>
            (await service.GetAllAsync(meta, CurrentUser.From(user), cancellationToken: ct)).ToHttpResult());

        group.MapGet("/{id}", async ({{Key}} id, I{{Entity}}Service service, ClaimsPrincipal user, CancellationToken ct) =>
            (await service.GetByIdAsync(id, CurrentUser.From(user), cancellationToken: ct)).ToHttpResult());

        group.MapPost("/", async ({{Entity}}DetailsDto dto, I{{Entity}}Service service, ClaimsPrincipal user, CancellationToken ct) =>
            (await service.InsertAsync(dto, CurrentUser.From(user), ct)).ToHttpResult());

        group.MapPut("/{id}", async ({{Key}} id, {{Entity}}DetailsDto dto, I{{Entity}}Service service, ClaimsPrincipal user, CancellationToken ct) =>
        {
            dto.Id = id;

            return (await service.UpdateAsync(dto, CurrentUser.From(user), ct)).ToHttpResult();
        });

        // JsonPatchDocument is Newtonsoft-based, so it can not be bound by System.Text.Json.
        group.MapPatch("/{id}", async ({{Key}} id, HttpRequest request, I{{Entity}}Service service, ClaimsPrincipal user, CancellationToken ct) =>
        {
            using var reader = new StreamReader(request.Body);
            var patch = JsonConvert.DeserializeObject<JsonPatchDocument<{{Entity}}DetailsDto>>(await reader.ReadToEndAsync(ct));

            if (patch is null)
                return Results.BadRequest();

            return (await service.PatchUpdateAsync(id, patch, CurrentUser.From(user), ct)).ToHttpResult();
        }).Accepts<object>("application/json-patch+json");

        group.MapDelete("/{id}", async ({{Key}} id, I{{Entity}}Service service, ClaimsPrincipal user, CancellationToken ct) =>
            (await service.DeactivateByIdAsync(id, CurrentUser.From(user), cancellationToken: ct)).ToHttpResult());

        return group;
    }
}
```

- [ ] **Step 14: Run test to verify it passes**

Run: `dotnet test src/BaseCrud.Tests --filter "FullyQualifiedName~SkillTemplateTests"`
Expected: PASS for `int` and `Guid`. If compilation fails, the assertion message lists the Roslyn errors — fix the template, not the test.

- [ ] **Step 15: Run the whole test project**

Run: `dotnet test src/BaseCrud.Tests`
Expected: PASS.

- [ ] **Step 16: Commit**

```bash
git add src/BaseCrud.Tests skills/basecrud/templates
git commit -m "Add BaseCrud skill C# templates with a Roslyn compile test."
```

---

### Task 6: `SKILL.md` router, setup and add-feature references

**Files:**
- Create: `skills/basecrud/SKILL.md`
- Create: `skills/basecrud/references/setup.md`
- Create: `skills/basecrud/references/add-crud-feature.md`

**Interfaces:**
- Consumes: template file names and type names from Task 5.
- Produces: router rows pointing at `references/{setup,add-crud-feature,querying,customizing,errors-troubleshooting,upgrading,frontend}.md` (Tasks 6–8 create all of them).

Every reference file uses this skeleton: `# Title`, `## When to use`, `## Steps` (numbered), `## Example`, `## Pitfalls`, `## Verify`.

- [ ] **Step 1: Create `skills/basecrud/SKILL.md`** with exactly this content:

````markdown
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
````

- [ ] **Step 2: Create `skills/basecrud/references/setup.md`** with these sections and facts (code blocks verbatim):

  - **When to use:** first BaseCrud use in a project, or services not resolving from DI.
  - **Steps:**
    1. Packages: `dotnet add package BaseCrud.ALL`, or individually `BaseCrud.EntityFrameworkCore` + `BaseCrud.PrimeNg` (both pull in `BaseCrud` and `BaseCrud.Abstractions`). Package major = .NET major (10.x ↔ net10.0, EF Core 10).
    2. `DbContext` with a `DbSet<TEntity>` per entity; registered with `AddDbContext<T>()` as usual. The service template takes the concrete context type.
    3. Copy `templates/UserProfile.cs.txt` (`CurrentUser : IUserProfile<{{UserKey}}>`, `CurrentUser.From(ClaimsPrincipal)`); explain that `{{UserKey}}` must match the services' `TUserKey` (use `int` if unsure) and that a `null` profile is allowed.
    4. Register BaseCrud:
       ```csharp
       using System.Reflection;
       using BaseCrud;
       using BaseCrud.Abstractions;

       builder.Services.AddBaseCrudService(new BaseCrudServiceOptions
       {
           Assemblies = [Assembly.GetExecutingAssembly()]
       });
       ```
       List every assembly that contains CRUD services, `IDtoMapping` classes, `IFilterExpression` classes or `IGlobalFilterExpression` classes. `IGlobalFilterExpression` must live in the **entity's** assembly.
    5. JSON for `PrimeTableMetaData`:
       ```csharp
       using BaseCrud.PrimeNg;

       // Controllers
       builder.Services.AddControllers()
           .AddJsonOptions(o =>
           {
               o.JsonSerializerOptions.Converters.Add(new FilterMetadataConverter());
               o.JsonSerializerOptions.Converters.Add(new PrimeTableMetaConverter());
           })
           .AddNewtonsoftJson(); // only if you expose JSON Patch endpoints

       // Minimal APIs
       builder.Services.ConfigureHttpJsonOptions(o =>
       {
           o.SerializerOptions.Converters.Add(new FilterMetadataConverter());
           o.SerializerOptions.Converters.Add(new PrimeTableMetaConverter());
       });
       ```
       Note: converters are optional — BaseCrud converts raw `JsonElement`/Newtonsoft values itself — but recommended. `AddNewtonsoftJson` needs package `Microsoft.AspNetCore.Mvc.NewtonsoftJson`; with it, MVC uses Newtonsoft for all bodies, which BaseCrud supports.
    6. Authorization: the endpoint templates carry `[Authorize]` / `.RequireAuthorization()`. The app must configure authentication (`AddAuthentication(...)` with the project's scheme), `AddAuthorization()`, and `app.UseAuthentication(); app.UseAuthorization();` — otherwise every endpoint returns 401/500. If the project has no auth yet, ask the user; do not silently remove the attribute. `CurrentUser.From` reads `ClaimTypes.NameIdentifier`; adjust it to the project's claim.
    6. Copy `templates/ServiceResultHttpExtensions.cs.txt` once per project.
  - **Pitfalls:** registering services manually (duplicate registrations); forgetting an assembly (`MissingDtoMappingException` at startup or service not resolvable); `IUserProfile` key type mismatch with `TUserKey` (compile error); calling `AddBaseCrudService` twice.
  - **Verify:** app starts; resolving `I{Entity}Service` from a scope works.

- [ ] **Step 3: Create `skills/basecrud/references/add-crud-feature.md`** with these sections and facts:

  - **When to use:** "add CRUD/API for entity X".
  - **Steps:**
    0. Pick the key type → `{{Key}}` (`int`, `long`, `Guid`, any `struct, IEquatable<T>`). Templates always use the 5-parameter generic form `BaseCrudService<TEntity, TDto, TDtoFull, TKey, TUserKey>`, which works for every key. Shorter forms exist for `int` keys (`EntityBase`, `IDataTransferObject<TEntity>`, `IDtoMapping<TEntity, TDto>`, `IEfCrudService<TEntity, TDto, TDtoFull>`, `BaseCrudService<TEntity, TDto, TDtoFull>`) — follow what the project already uses.
    1. Entity from `templates/Entity.cs.txt` (derives `EntityBase<{{Key}}>`: `Id`, `Active`, `CreatedBy`, `CreatedDate`, `LastModifiedBy`, `LastModifiedDate`).
    2. DTOs from `templates/Dtos.cs.txt`: list DTO (`{{Entity}}Dto`) for tables, details DTO (`{{Entity}}DetailsDto`) for get-by-id/insert/update. Single-DTO variant: pass the same type as `TDto` and `TDtoFull` and write one mapping.
    3. Mapping class from `templates/DtoMappings.cs.txt` — explicit interface implementations are required because both interfaces declare the same property names.
    4. Interface from `templates/IService.cs.txt`; implementation from `templates/Service.cs.txt` (constructor takes the concrete `DbContext` and `IDtoMappingRegistry`; extra dependencies like `ILogger<T>` can be added).
    5. `DbSet<{{Entity}}>` on the context; add an EF migration if the project uses migrations (`dotnet ef migrations add Add{{Entity}}`).
    6. Endpoints — detect style: if the project has classes deriving `ControllerBase`/`Controller`, use `templates/Controller.cs.txt`; if `Program.cs` or endpoint files call `MapGet`/`MapPost`/`MapGroup`, use `templates/MinimalApiEndpoints.cs.txt` and call `app.Map{{Entities}}Endpoints();`; if neither exists, ask the user. Route table: `POST /api/{{Entities}}/query` (GetAll, body `PrimeTableMetaData`), `GET /{id}`, `POST /`, `PUT /{id}`, `PATCH /{id}` (`application/json-patch+json`), `DELETE /{id}` (soft delete via `DeactivateByIdAsync`).
  - **Example:** the rendered `Product` entity + mapping (render the templates with `{{Entity}}=Product`, `{{Key}}=Guid`).
  - **Pitfalls:** non-translatable `SelectExpression`; update mapping not copying fields; adding the service to DI by hand; forgetting `DbSet`; PATCH with controllers but without `AddNewtonsoftJson()`; Guid keys must be default (`Guid.Empty`) on insert, `int` keys `0` (`validation.id.*` errors otherwise).
  - **Verify:** build; start; `POST /api/{{Entities}}` then `POST /api/{{Entities}}/query` with `{ "first": 0, "rows": 10 }` returns the row.

- [ ] **Step 4: Commit**

```bash
git add skills/basecrud/SKILL.md skills/basecrud/references/setup.md skills/basecrud/references/add-crud-feature.md
git commit -m "Add BaseCrud skill router, setup and add-feature guides."
```

---

### Task 7: Querying, customizing, errors and upgrading references

**Files:**
- Create: `skills/basecrud/references/querying.md`
- Create: `skills/basecrud/references/customizing.md`
- Create: `skills/basecrud/references/errors-troubleshooting.md`
- Create: `skills/basecrud/references/upgrading.md`

**Interfaces:**
- Consumes: error keys from Tasks 2–3; `ServiceResultHttpExtensions` from Task 5.

- [ ] **Step 1: Before writing, verify names** — run from repo root:

```bash
graphify query "ICrudService read methods GetAllAsync GetListAsync GetFullEntityListAsync GetEntityListAsync GetByIdAsync TResult overloads" --budget 2000
graphify query "BaseCrudServiceExtensions Ok BadRequest NotFound InternalServerError helpers" --budget 1500
```

Expected: every member listed below appears. If a name differs, use the real name.

- [ ] **Step 2: Create `querying.md`** with:

  - Read-method table (method → returns → use for):

    | Method | Returns | Use for |
    |---|---|---|
    | `GetAllAsync(meta, user)` | `ServiceResult<QueryResult<TDto>>` (`Items`, `TotalItems`) | paged/filtered/sorted tables |
    | `GetAllAsync<TResult>(meta, user)` | `ServiceResult<QueryResult<TResult>>` | same, another registered DTO |
    | `GetListAsync(user)` / `GetListAsync<TResult>(user)` | `ServiceResult<IAsyncEnumerable<…>>` | dropdowns, exports (no paging) |
    | `GetFullEntityListAsync(user)` | `ServiceResult<IAsyncEnumerable<TDtoFull>>` | full list in details shape |
    | `GetEntityListAsync(user)` | `ServiceResult<IAsyncEnumerable<TEntity>>` | internal use, untracked entities |
    | `GetByIdAsync(id, user)` / `GetByIdAsync<TResult>(id, user)` | `ServiceResult<TDtoFull?>` / `<TResult?>` | details |
    | `GetEntityByIdAsync(id, user)` | `ServiceResult<TEntity?>` | internal use |

    All read methods accept optional `customAction` and `cancellationToken` (use named arguments).
  - `TResult` overloads: `TResult : class, IDataTransferObject<TEntity, TKey>` with a registered mapping, else `MissingDtoMappingException` at call time.
  - `PrimeTableMetaData` server-side behavior: `First` ≥ 0, `Rows` ≥ 1 (else 400 `first-number-below-one` / `rows-number-below-one`); one sort field (`SortOrder == 1` ascending, anything else descending); results always ordered by `Id` last; filters ANDed; null-value filters skipped; `date*` match modes compare whole calendar days (legacy `is`/`isNot`/`before`/`after` exact); unknown match mode → 400 through the service, `InvalidFilterValueException` from direct `ExpressionBuilder`/`GetQuery` calls; field names case-insensitive; values converted to the property type; only `Active` rows are returned (deactivation is soft). Link: "The full wire contract, match modes and rules are in `frontend.md`."
  - Building `PrimeTableMetaData` in C# (tests, server-side calls):
    ```csharp
    var meta = new PrimeTableMetaData
    {
        First = 0,
        Rows = 20,
        SortField = "price",
        SortOrder = -1,
        Filters = new Dictionary<string, FilterMetadata>
        {
            ["name"] = new() { MatchMode = "contains", Value = "phone" }
        }
    };
    ServiceResult<QueryResult<ProductDto>> result = await service.GetAllAsync(meta, userProfile: null);
    ```

- [ ] **Step 3: Create `customizing.md`** with the decision ladder (cheapest first) and these code blocks:

  1. `customAction` — per-call scoping:
     ```csharp
     ServiceResult<QueryResult<OrderDto>> result = await service.GetAllAsync(
         meta,
         user,
         customAction: ctx => ValueTask.FromResult(
             ctx.Queryable.Where(o => o.CreatedBy == ctx.UserProfile!.UserName)));
     ```
     `CrudActionContext` members: `Queryable`, `UserProfile`, `DataTableMetaData`, `CancellationToken`. Runs after filters/global search and before counting/paging. Available on every read method and `DeactivateByIdAsync`.
     For "every query of this service", override the public virtual methods and pass a fixed `customAction` to `base` (show `GetAllAsync` override calling `base.GetAllAsync(meta, user, ctx => …, cancellationToken)`).
  2. `IFilterExpression<TEntity>` (entity needs a parameterless constructor; class needs one too; discovered from `Assemblies`; one class per entity):
     ```csharp
     using BaseCrud.Expressions;
     using BaseCrud.Expressions.Filter;

     // Rules for the frontend: "inStock" (no value), "priceBetween" (PriceRange { From, To }).
     public sealed class ProductFilters : IFilterExpression<Product>
     {
         public Func<FilterExpressions<Product>, FilterExpressions<Product>> FilterExpressions
             => filters => filters
                 .ForProperty(p => p.Name, b => b
                     .HasFilter((p, value) => p.Name.ToLower().Contains(value.ToLower()),
                         ExpressionConstraintsEnum.Contains))
                 .AddRule("inStock", p => p.StockQuantity > 0)
                 .AddRule<PriceRange>("priceBetween", (p, range) => p.Price >= range.From && p.Price <= range.To);
     }

     public sealed class PriceRange
     {
         public decimal From { get; set; }
         public decimal To { get; set; }
     }
     ```
     Explain: `ForProperty` replaces the default comparison for one property + match mode; `AddRule(name, predicate)` = value-less rule, frontend sends `{ "<name>": { "value": null, "matchMode": "rule" } }`; `AddRule<TValue>(name, predicate)` = rule with a value (`TValue : new()`), frontend sends `{ "<name>": { "value": <TValue as JSON>, "matchMode": "rule" } }`. Rule names are case-sensitive and are the contract with the frontend — keep the comment listing them up to date. Unknown rule → 400 `validation.datatable.invalid-rule`; unconvertible rule value → 400 `invalid-filter-value`.
     Before shipping a rule with an object value, verify it deserializes with the project's JSON setup by calling `GetAllAsync` in a test.
  3. `IGlobalFilterExpression<TEntity, TKey>` (in the entity's assembly; first implementation found is used):
     ```csharp
     using BaseCrud.Abstractions.Expressions;

     public sealed class ProductGlobalFilter : IGlobalFilterExpression<Product, Guid>
     {
         public Expression<Func<Product, bool>> GlobalSearchExpression(string strSearch)
             => p => p.Name.Contains(strSearch) || (p.Description != null && p.Description.Contains(strSearch));
     }
     ```
     Without it, `globalFilter` is ignored.
  4. Override a public `virtual` method; list protected members available: `DbContext`, `Set`, `QueryableOfActive`, `QueryableOfUntrackedActive`, `MappingRegistry`, `ExpressionBuilder`, `HandleGetAllQueryAsync`, `GetQuery`, `RetrieveDataAsync`, `HandleGlobalFilter`, `HandleSelection`, `CheckInsertValidity`, `CheckUpdateValidityAsync`, `HandleSaveChangesAsync`, `HandleUpdateAsync`, `HandleInsertAsync`; failure results via `ServiceResult.BadRequest(...)`, `NotFound(...)` etc. Example: override `InsertAsync(TDtoFull, …)` to validate a business rule and return `ServiceResult.BadRequest(new ValidationServiceError("Price must be positive", "product.price-not-positive"))` before calling `base.InsertAsync`. `DeactivateByIdAsync` is not virtual — add a new method instead.
  5. JSON Patch: `PatchUpdateAsync(id, JsonPatchDocument<TDtoFull>, user)` — supported ops `add`, `remove`, `replace`, `test`; `move`/`copy` and any op on `/id` rejected (`validation.jsonPatch.unsupportedOperation`, `validation.jsonPatch.idImmutable`); apply errors → `validation.jsonPatch.applyFailed`. Patch goes through `UpdateMappingToEntity`. Also mention the setter-based overloads `PatchUpdateAsync(id, setters => setters.SetProperty(p => p.Price, 10m), user)` and the predicate bulk overload.

- [ ] **Step 4: Create `errors-troubleshooting.md`** with:

  - `ServiceResult` API: `IsSuccess` (2xx), `StatusCode`, `Errors` (`IEnumerable<ServiceError>`), `ServiceResult<T>.Result`, `TryGetResult(out T?)`, `Match(onSuccess, onFail)`; implicit conversion from `T` (null → 204). Error types: `ServiceError(ErrorMessage, ErrorKey, Description?)`, `ValidationServiceError`, `DataTableValidationServiceError`, `IdValidationServiceError`, `NotFoundServiceError`, `DatabaseUpdateError`.
  - HTTP mapping: copy `templates/ServiceResultHttpExtensions.cs.txt`; error body is a JSON array of `ServiceError`.
  - Error-key table — build it from `src/BaseCrud/Errors/Keys/*.cs` in the BaseCrud repo (or from this list):

    | Key | Status | Cause | Fix |
    |---|---|---|---|
    | `db.not-found-by-id` | 404 | no active row with that id | check id / row was deactivated |
    | `db.is-deactivated` | 400 | updating a deactivated row | reactivate or reject in UI |
    | `db.insert-error` / `db.update-error` | 400/500 | `DbUpdateException` | constraint violation; inspect inner exception in logs |
    | `no-entities-to-change` | 400 | bulk patch matched nothing | check predicate |
    | `validation.error` | 400 | generic validation | read `errorMessage` |
    | `validation.id.not-zero` / `validation.id.invalid-id-should-be-default` | 400 | insert with an id set | send default id on insert |
    | `validation.id.is-zero` / `validation.id.invalid-id-should-not-be-default` / `validation.id.empty-guid` | 400 | update without id | send the id |
    | `validation.datatable.rows-number-below-one` | 400 | `rows < 1` | send `rows ≥ 1` |
    | `validation.datatable.first-number-below-one` | 400 | `first < 0` | send `first ≥ 0` |
    | `validation.datatable.invalid-sort-field` | 400 | sort field not an entity property | fix name |
    | `validation.datatable.invalid-filter-field` | 400 | filter key not an entity property | fix name or use a rule |
    | `validation.datatable.invalid-filter-value` | 400 | value not convertible / mode not applicable to type | fix value or mode |
    | `validation.datatable.invalid-match-mode` | 400 | unknown match mode | use a listed mode |
    | `validation.datatable.invalid-rule` | 400 | rule not registered (or value/no-value mismatch) | register with `AddRule` |
    | `validation.jsonPatch.idImmutable` / `unsupportedOperation` / `applyFailed` | 400 | bad JSON Patch | see customizing.md |

    Before publishing, check each status against the code (`rg -n "ErrorKeys\." src`) and correct the table.
  - Symptom → cause → fix list: `MissingDtoMappingException` (mapping missing / assembly not scanned); `DuplicateDtoMappingException` (two classes map the same pair); "could not be translated" (method call in `SelectExpression`); `InvalidOperationException: Unable to resolve service for type I…Service` (assembly not in `Assemblies`, interface not deriving `ICrudService`/`IEfCrudService`, or class abstract); update wipes fields (`UpdateMappingToEntity`); 404 after deactivate (expected: reads only see active rows); PATCH body ignored or 415 (Newtonsoft not configured / wrong content type); `globalFilter` has no effect (no `IGlobalFilterExpression` in the entity's assembly).

- [ ] **Step 5: Create `upgrading.md`** with per-version entries (version → changes → consumer edits):

  - **1.x → 2.0**: AutoMapper removed; add `IDtoMapping` classes, inject `IDtoMappingRegistry` instead of `IMapper`. Full guide: https://inomjonismaylov.github.io/BaseCrud/docs/migration-2.0.html (source `docs/docs/migration-2.0.md`).
  - **10.0.1**: `GetByIdAsync<TResult>`, `GetAllAsync<TResult>`, `GetListAsync<TResult>` added — no edits needed.
  - **10.0.2**: paging always ordered by `Id` as tie-breaker — results may reorder; no edits needed.
  - **10.1.0**: case-insensitive sort/filter fields; unknown field → 400 instead of 500; filter values converted to property type; `in`/`notIn` via `ExpressionBuilder`. Edit: remove client-side workarounds that capitalized field names; handle 400 `validation.datatable.*` in clients.
  - **10.2.0**: null-value filters skipped; `notIn` works; `dateIs`/`dateIsNot`/`dateBefore`/`dateAfter` work and compare whole calendar days (`dateIsNot` includes `null` dates; legacy `is`/`isNot`/`before`/`after` stay exact); new `ExpressionConstraintsEnum` members `DateIs`/`DateIsNot`/`DateBefore`/`DateAfter`; unknown match mode → 400 `invalid-match-mode` (direct `ExpressionBuilder`/`GetQuery` callers get `InvalidFilterValueException`); unknown rule → 400 `invalid-rule`; multiple filters/rules no longer fail with 500; a second host in one process (integration tests) no longer throws during filter registration — remove test workarounds such as one-time registration guards. Edits: remove frontend code that stripped cleared filters only to avoid 500s (harmless to keep); clients that relied on unknown modes acting as `equals` must send `equals`; clients should send date-mode values as local `yyyy-MM-dd`; custom property filters registered for `Equals` that should also handle the `date*` modes must be registered for the new constraints.
  - Footer: "Source of truth: `CHANGELOG.md` in the BaseCrud repo."

- [ ] **Step 6: Commit**

```bash
git add skills/basecrud/references
git commit -m "Add BaseCrud skill querying, customizing, errors and upgrading guides."
```

---

### Task 8: Frontend reference and Angular/PrimeNG templates

**Files:**
- Create: `skills/basecrud/references/frontend.md`
- Create: `skills/basecrud/templates/frontend/basecrud.ts.txt`
- Create: `skills/basecrud/templates/frontend/lazy-table.component.ts.txt`
- Create: `skills/basecrud/templates/frontend/lazy-table.component.html.txt`

**Interfaces:**
- Consumes: routes from Task 5 (`POST /api/{{Entities}}/query`), error keys from Tasks 2–3.
- Produces: TS exports `BaseCrudMatchMode`, `FilterMetadata`, `PrimeTableMetaData`, `QueryResult<T>`, `ServiceError`, `toBaseCrudMeta(event, extraFilters?)`, `rule(value?)`, `baseCrudErrors(error)`.

- [ ] **Step 1: Create `templates/frontend/basecrud.ts.txt`**

```ts
import { FilterMetadata as PrimeFilterMetadata, SortMeta } from 'primeng/api';
import { TableLazyLoadEvent } from 'primeng/table';

export type BaseCrudMatchMode =
  | 'equals' | 'notEquals'
  | 'contains' | 'startsWith' | 'endsWith'
  | 'lessThan' | 'lessThanOrEqual' | 'greaterThan' | 'greaterThanOrEqual'
  | 'in' | 'notIn'
  | 'dateIs' | 'dateIsNot' | 'dateBefore' | 'dateAfter'
  | 'is' | 'isNot' | 'before' | 'after'
  | 'rule';

export interface FilterMetadata {
  value: unknown;
  matchMode: BaseCrudMatchMode;
}

export interface PrimeTableMetaData {
  first: number;
  rows: number;
  sortField: string | null;
  sortOrder: 1 | -1;
  filters: Record<string, FilterMetadata>;
  globalFilter: string | null;
}

export interface QueryResult<T> {
  items: T[];
  totalItems: number;
}

export interface ServiceError {
  errorMessage: string;
  errorKey: string;
  description?: string | null;
}

const DEFAULT_ROWS = 10;

function isEmpty(value: unknown): boolean {
  return value === null || value === undefined || value === '' || (Array.isArray(value) && value.length === 0);
}

const DAY_MODES = new Set<string>(['dateIs', 'dateIsNot', 'dateBefore', 'dateAfter']);

/** BaseCrud compares date modes by calendar day; send the local day so UTC conversion cannot shift it. */
function toLocalDay(value: Date): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${value.getFullYear()}-${pad(value.getMonth() + 1)}-${pad(value.getDate())}`;
}

/**
 * Converts a PrimeNG lazy-load event into the body BaseCrud's GetAll endpoint accepts.
 * BaseCrud takes one constraint per field and one sort field, so menu-mode constraint lists
 * keep their first non-empty constraint and multi-sort keeps its first column.
 */
export function toBaseCrudMeta(
  event: TableLazyLoadEvent,
  extraFilters: Record<string, FilterMetadata> = {},
): PrimeTableMetaData {
  const filters: Record<string, FilterMetadata> = {};

  for (const [field, raw] of Object.entries(event.filters ?? {})) {
    if (field === 'global') continue;

    const constraints = (Array.isArray(raw) ? raw : [raw]) as PrimeFilterMetadata[];
    const active = constraints.find((c) => c && !isEmpty(c.value));

    if (active) {
      const matchMode = (active.matchMode ?? 'equals') as BaseCrudMatchMode;
      const value = DAY_MODES.has(matchMode) && active.value instanceof Date ? toLocalDay(active.value) : active.value;
      filters[field] = { value, matchMode };
    }
  }

  Object.assign(filters, extraFilters);

  const sort: SortMeta | undefined = event.multiSortMeta?.[0];
  const sortField = sort?.field ?? (typeof event.sortField === 'string' ? event.sortField : null);
  const sortOrder: 1 | -1 = (sort?.order ?? event.sortOrder ?? 1) === -1 ? -1 : 1;
  const global = typeof event.globalFilter === 'string' ? event.globalFilter : null;

  return {
    first: event.first ?? 0,
    rows: event.rows ?? DEFAULT_ROWS,
    sortField,
    sortOrder,
    filters,
    globalFilter: global || null,
  };
}

/** A named server-side filter registered with AddRule; omit the value for value-less rules. */
export function rule(value: unknown = null): FilterMetadata {
  return { value, matchMode: 'rule' };
}

/** Extracts BaseCrud errors from an Angular HttpErrorResponse (or anything with an `error` body). */
export function baseCrudErrors(error: unknown): ServiceError[] {
  const body = (error as { error?: unknown } | null)?.error;

  if (Array.isArray(body)) return body as ServiceError[];
  if (body && typeof body === 'object' && 'errorKey' in body) return [body as ServiceError];

  return [];
}
```

- [ ] **Step 2: Create `templates/frontend/lazy-table.component.ts.txt`**

```ts
import { Component, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { TableLazyLoadEvent, TableModule } from 'primeng/table';
import { MultiSelectModule } from 'primeng/multiselect';
import { CheckboxModule } from 'primeng/checkbox';
import { InputTextModule } from 'primeng/inputtext';
import { FilterMetadata, QueryResult, ServiceError, baseCrudErrors, rule, toBaseCrudMeta } from './basecrud';

export interface ProductDto {
  id: string;
  name: string;
  price: number;
  status: number;
}

@Component({
  selector: 'app-products-table',
  standalone: true,
  imports: [TableModule, MultiSelectModule, CheckboxModule, InputTextModule, FormsModule],
  templateUrl: './lazy-table.component.html',
})
export class ProductsTableComponent {
  private readonly http = inject(HttpClient);
  private lastEvent: TableLazyLoadEvent = { first: 0, rows: 10 };

  readonly items = signal<ProductDto[]>([]);
  readonly total = signal(0);
  readonly loading = signal(false);
  readonly errors = signal<ServiceError[]>([]);

  onlyInStock = false;

  readonly statusOptions = [
    { label: 'Draft', value: 0 },
    { label: 'Active', value: 1 },
    { label: 'Archived', value: 2 },
  ];

  load(event: TableLazyLoadEvent): void {
    this.lastEvent = event;
    this.loading.set(true);

    // "inStock" must be registered on the backend with AddRule("inStock", ...).
    const extra: Record<string, FilterMetadata> = this.onlyInStock ? { inStock: rule() } : {};

    this.http.post<QueryResult<ProductDto>>('/api/Products/query', toBaseCrudMeta(event, extra)).subscribe({
      next: (result) => {
        this.items.set(result.items);
        this.total.set(result.totalItems);
        this.errors.set([]);
        this.loading.set(false);
      },
      error: (error) => {
        this.errors.set(baseCrudErrors(error));
        this.loading.set(false);
      },
    });
  }

  toggleInStock(): void {
    this.load({ ...this.lastEvent, first: 0 });
  }
}
```

- [ ] **Step 3: Create `templates/frontend/lazy-table.component.html.txt`**

```html
<label>
  <p-checkbox [(ngModel)]="onlyInStock" [binary]="true" (onChange)="toggleInStock()" />
  Only in stock
</label>

@for (error of errors(); track error.errorKey) {
  <p class="error">{{ error.errorKey }}</p>
}

<p-table
  [value]="items()"
  [lazy]="true"
  (onLazyLoad)="load($event)"
  [totalRecords]="total()"
  [loading]="loading()"
  [paginator]="true"
  [rows]="10"
  filterDisplay="row"
  dataKey="id">
  <ng-template #header>
    <tr>
      <th pSortableColumn="name">Name <p-sortIcon field="name" /></th>
      <th pSortableColumn="price">Price <p-sortIcon field="price" /></th>
      <th>Status</th>
    </tr>
    <tr>
      <th><p-columnFilter type="text" field="name" matchMode="contains" [showMenu]="false" /></th>
      <th><p-columnFilter type="numeric" field="price" matchMode="greaterThanOrEqual" [showMenu]="false" /></th>
      <th>
        <p-columnFilter field="status" matchMode="in" [showMenu]="false">
          <ng-template #filter let-value let-filter="filterCallback">
            <p-multiSelect
              [ngModel]="value"
              [options]="statusOptions"
              optionLabel="label"
              optionValue="value"
              placeholder="Any"
              (onChange)="filter($event.value)" />
          </ng-template>
        </p-columnFilter>
      </th>
    </tr>
  </ng-template>
  <ng-template #body let-product>
    <tr>
      <td>{{ product.name }}</td>
      <td>{{ product.price }}</td>
      <td>{{ product.status }}</td>
    </tr>
  </ng-template>
</p-table>
```

- [ ] **Step 4: Create `references/frontend.md`** — self-contained (the Angular app may be in another repo). Sections:

  1. **When to use** — building or changing a UI that calls a BaseCrud API.
  2. **Endpoint contract** — `GetAll` is `POST` with a JSON body (shape below), response `{ "items": T[], "totalItems": number }`. Other endpoints (default routes from the backend templates; confirm with the backend/OpenAPI): `GET /api/{Entities}/{id}`, `POST /api/{Entities}`, `PUT /api/{Entities}/{id}`, `PATCH /api/{Entities}/{id}` with `Content-Type: application/json-patch+json` (ops `add`/`remove`/`replace`/`test`; never touch `/id`), `DELETE /api/{Entities}/{id}` (soft delete). Success with no body = `204`.
  3. **Request body** — verbatim JSON example from the spec (`first`, `rows`, `sortField`, `sortOrder`, `globalFilter`, `filters` with `age`, `status`, `name`, `onlyMine`, `overdueDays`), followed by field rules: `first` ≥ 0, `rows` ≥ 1; one `sortField` (camelCase ok), `sortOrder` `1` asc / `-1` desc, ties broken by `id`; `globalFilter` only works if the backend has an `IGlobalFilterExpression` for the entity — ask before relying on it.
  4. **Filter cookbook** —
     - Key = entity property (camelCase ok; must be on the **entity**, not only on the DTO) or a rule name with `matchMode: "rule"`.
     - One filter object per key; all filters are ANDed; `value: null` (cleared filter) is ignored.
     - Match-mode table:

       | Match mode | Field types | Value |
       |---|---|---|
       | `equals`, `notEquals` (also `is`, `isNot`) | any | scalar |
       | `contains`, `startsWith`, `endsWith` | string | string |
       | `lessThan`, `lessThanOrEqual`, `greaterThan`, `greaterThanOrEqual` | number, date | scalar |
       | `in`, `notIn` | any | array |
       | `dateIs`, `dateIsNot`, `dateBefore`, `dateAfter` | date | `yyyy-MM-dd` (whole calendar day; `dateIsNot` also matches `null` dates) |
       | `before`, `after` (legacy) | date | ISO-8601 string (exact instant) |
       | `rule` | — (key is a rule name) | `null` or the rule's value |
       | missing | any | same as `equals` |

     - Value conversion: numbers, numeric strings, ISO dates, GUID strings, enum numbers or names, booleans, arrays for `in`/`notIn`. For the `date*` modes send the local day as `yyyy-MM-dd` — `JSON.stringify(new Date())` produces UTC and can shift the day; the adapter does this formatting.
     - Errors you can get: `invalid-filter-field`, `invalid-filter-value`, `invalid-match-mode`, `invalid-rule`, `invalid-sort-field` (all under `validation.datatable.`, status 400).
     - Recipes (each with the JSON filter entry): text search (`contains`); status multiselect (`in` with array); boolean checkbox (`equals` true/false); "only mine"/"in stock" toggle (value-less rule); numeric or date range (one key can hold only one constraint → ask backend for a rule like `priceBetween` with `{ "from": 10, "to": 50 }`); exclude values (`notIn`).
  5. **PrimeNG adapter** — copy `templates/frontend/basecrud.ts.txt` as `basecrud.ts`; explain `toBaseCrudMeta(event, extraFilters)`, `rule(value?)`, `baseCrudErrors(error)`; use `filterDisplay="row"` (one constraint per column = what BaseCrud supports); menu-mode extra constraints and extra sort columns are dropped by the adapter. Full component: `templates/frontend/lazy-table.component.ts.txt` + `.html.txt` (Angular 17+ control flow, PrimeNG 18+ `#header`/`#body` templates; for older PrimeNG use `pTemplate="header"`).
  6. **Errors in the UI** — non-2xx bodies are `ServiceError[]` (`errorMessage`, `errorKey`, `description?`); show translated text by `errorKey`; suggested messages for the `validation.datatable.*` keys; on `500`, show a generic message.
  7. **Coordinating with backend agents** — use only entity property names and registered rule names; need a new filter kind → request a rule from the backend with name, value type and meaning (backend guide: `references/customizing.md`, `AddRule`); never encode logic in string values.

- [ ] **Step 5: Commit**

```bash
git add skills/basecrud/references/frontend.md skills/basecrud/templates/frontend
git commit -m "Add BaseCrud skill frontend guide and Angular PrimeNG templates."
```

---

### Task 9: Docs page, README, maintenance note

**Files:**
- Create: `docs/docs/ai-agents.md`
- Modify: `docs/docs/toc.yml`
- Modify: `README.md`
- Modify: `CHANGELOG.md` (top)

- [ ] **Step 1: Create `docs/docs/ai-agents.md`**

````markdown
# Using BaseCrud with AI agents

The BaseCrud repository ships an agent skill in [`skills/basecrud`](https://github.com/InomjonIsmaylov/BaseCrud/tree/master/skills/basecrud).
It teaches coding agents (Cursor, Claude Code, and others that read `SKILL.md` skills) how to set up BaseCrud,
add CRUD features, query and filter data, customize services, handle errors, upgrade, and build PrimeNG
tables against a BaseCrud API.

## Install

Copy the `skills/basecrud` folder into your project:

| Agent | Destination |
|---|---|
| Cursor | `.cursor/skills/basecrud/` |
| Claude Code | `.claude/skills/basecrud/` |
| Other | `.agents/skills/basecrud/` |

Copy it into the frontend repository too if your Angular app lives separately; agents there use
`references/frontend.md`.

## Keep it current

The skill states the BaseCrud version it was written for. When you upgrade the packages, copy the skill
from the matching release tag.
````

- [ ] **Step 2: Append to `docs/docs/toc.yml`**

```yaml
- name: Using BaseCrud with AI agents
  href: ai-agents.md
```

- [ ] **Step 3: Update `README.md`** — append:

```markdown

AI coding agents: see [`skills/basecrud`](skills/basecrud/SKILL.md) and [Using BaseCrud with AI agents](docs/docs/ai-agents.md).
```

- [ ] **Step 4: Add the maintenance note to `CHANGELOG.md`** — directly below `# Changelog`:

```markdown

> Maintainers: a behavior change must also update `skills/basecrud/SKILL.md` (version line) and
> `skills/basecrud/references/upgrading.md`.
```

- [ ] **Step 5: Commit**

```bash
git add docs/docs/ai-agents.md docs/docs/toc.yml README.md CHANGELOG.md
git commit -m "Document the BaseCrud agent skill."
```

---

### Task 10: Accuracy pass, graph update, scenario testing

**Files:**
- Modify (only if problems are found): files under `skills/basecrud/`

- [ ] **Step 1: Check every backticked identifier in the skill exists**

Run from repo root:

```bash
rg -o '`[A-Z][A-Za-z0-9]+(<[^`]*>)?`' skills/basecrud -N --no-filename | sort -u
```

For each identifier that is not a placeholder, JSON field, or template type (`Product`, `CurrentUser`, `ServiceResultHttpExtensions`, `PriceRange`, `ProductFilters`, `ProductGlobalFilter`, `Order*`), confirm with `rg -n "<Name>" src --glob '!**/obj/**'`. Fix any name that does not exist.

- [ ] **Step 2: Verify error-key statuses in `errors-troubleshooting.md`**

Run: `rg -n "ErrorKeys\." src --glob '!**/obj/**' -B3`
For each key, confirm the wrapping helper (`BadRequest`/`NotFound`/`InternalServerError`) matches the table's status; correct the table.

- [ ] **Step 3: Full test run and graph update**

Run: `dotnet test src/BaseCrud.slnx -c Release && graphify update .`
Expected: all tests PASS; graphify reports the update.

- [ ] **Step 4: Scenario testing (writing-skills)** — create a throwaway workspace outside the repo:

```bash
mkdir -p /tmp/basecrud-scenarios && cd /tmp/basecrud-scenarios
dotnet new web -n ShopApi -f net10.0
cd ShopApi
dotnet add reference /home/user01/RiderProjects/BaseCrud/src/BaseCrud.EntityFrameworkCore/BaseCrud.EntityFrameworkCore.csproj
dotnet add reference /home/user01/RiderProjects/BaseCrud/src/BaseCrud.PrimeNg/BaseCrud.PrimeNg.csproj
dotnet add package Microsoft.EntityFrameworkCore.Sqlite --version 10.0.15
mkdir -p .cursor/skills && cp -r /home/user01/RiderProjects/BaseCrud/skills/basecrud .cursor/skills/
```

Dispatch a fresh subagent per scenario (Task tool, `generalPurpose`), giving it only the workspace path and the prompt; tell it to read `.cursor/skills/basecrud/SKILL.md` first:

1. "Set up BaseCrud and add CRUD for a `Product` entity with a `Guid` key, exposed via Minimal APIs, using SQLite."
2. "Only return products created by the current user." (run on scenario 1's result)
3. Delete `ProductMappings` from scenario 1's result, then: "The app fails at startup with `MissingDtoMappingException` — fix it."
4. In `/tmp/basecrud-scenarios/shop-ui` (`npx -y @angular/cli@latest new shop-ui --defaults --skip-git`, then `npm i primeng @primeng/themes`, copy the skill to `.cursor/skills/`): "Show products from the ShopApi in a lazy table with a name search, a status multiselect, and an 'only in stock' toggle."

Pass criteria per scenario: `dotnet build` (or `npx ng build`) succeeds; backend app starts; golden rules followed (no manual DI registration, mapping copies `Id`/`Active`, results checked); the agent opened the reference file the router points to; for scenario 4 the request body matches the `frontend.md` contract and the toggle uses a rule (the agent either adds `AddRule("inStock", …)` on the backend or states that it must be added).

- [ ] **Step 5: Fix skill gaps and re-run failed scenarios**

For each miss, edit the relevant skill file to close the gap (clearer step, missing pitfall, wrong name), re-run that scenario with a fresh subagent, and repeat until it passes.

- [ ] **Step 6: Commit**

```bash
git add skills/basecrud graphify-out
git commit -m "Refine BaseCrud skill after scenario testing."
```
