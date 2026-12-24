using System.Linq.Expressions;
using System.Text.Json;
using BaseCrud.Expressions;
using BaseCrud.PrimeNg;
using Newtonsoft.Json;

namespace BaseCrud.Tests;

/// <summary>
/// Filter values arrive with whatever type the JSON deserializer picked (Newtonsoft: long/double/JArray,
/// System.Text.Json: JsonElement, PrimeTableMetaConverter: int/double/...), not the property type.
/// </summary>
public sealed class GetAllFilterValueTests : IDisposable
{
    private readonly TranslationDb _db = new();

    public void Dispose() => _db.Dispose();

    public static TheoryData<string> Deserializers => ["newtonsoft", "stj", "stj-prime-converter"];

    private static PrimeTableMetaData Parse(string deserializer, string filters)
    {
        string json = $$"""{ "first": 0, "rows": 10, "sortField": "key", "sortOrder": 1, "filters": {{{filters}}} }""";

        return deserializer switch
        {
            "newtonsoft" => JsonConvert.DeserializeObject<PrimeTableMetaData>(json)!,
            "stj" => System.Text.Json.JsonSerializer.Deserialize<PrimeTableMetaData>(json)!,
            _ => System.Text.Json.JsonSerializer.Deserialize<PrimeTableMetaData>(
                json, new JsonSerializerOptions { Converters = { new PrimeTableMetaConverter() } })!
        };
    }

    private async Task<string[]> KeysAsync(string deserializer, string filters)
    {
        var result = await _db.Service.GetAllAsync(Parse(deserializer, filters), null);

        Assert.True(result.IsSuccess, string.Join("; ", result.Errors.Select(e => e.ErrorMessage)));

        return result.Result!.Items.Select(t => t.Key).ToArray();
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task Multiple_property_filters_are_combined(string deserializer)
    {
        Assert.Equal(["abc"],
            await KeysAsync(deserializer,
                """ "languageId": { "value": 2, "matchMode": "equals" }, "key": { "value": "b", "matchMode": "contains" } """));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task Multiple_rules_are_combined(string deserializer)
    {
        Assert.Equal(["abc"],
            await KeysAsync(deserializer,
                """ "ranked": { "value": null, "matchMode": "rule" }, "languageTwo": { "value": null, "matchMode": "rule" } """));
        Assert.Equal(["abc"],
            await KeysAsync(deserializer,
                """ "minRank": { "value": 2, "matchMode": "rule" }, "maxRank": { "value": 2, "matchMode": "rule" } """));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task Rule_with_object_value_is_applied(string deserializer)
    {
        Assert.Equal(["abc", "beta"],
            await KeysAsync(deserializer, """ "rankBetween": { "value": { "from": 1, "To": 2 }, "matchMode": "rule" } """));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task Rule_with_malformed_object_value_returns_bad_request(string deserializer)
    {
        var result = await _db.Service.GetAllAsync(
            Parse(deserializer, """ "rankBetween": { "value": { "from": "x" }, "matchMode": "rule" } """), null);

        Assert.Equal(400, result.StatusCode);
        Assert.Equal("validation.datatable.invalid-filter-value", Assert.Single(result.Errors).ErrorKey);
    }

    [Theory]
    [InlineData("5")]
    [InlineData("\"x\"")]
    [InlineData("true")]
    [InlineData("[1, 2]")]
    public async Task Rule_with_non_object_value_for_object_rule_returns_bad_request(string value)
    {
        foreach (string deserializer in new[] { "newtonsoft", "stj", "stj-prime-converter" })
        {
            var result = await _db.Service.GetAllAsync(
                Parse(deserializer, $$""" "rankBetween": { "value": {{value}}, "matchMode": "rule" } """), null);

            Assert.Equal(400, result.StatusCode);
            Assert.Equal("validation.datatable.invalid-filter-value", Assert.Single(result.Errors).ErrorKey);
        }
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task Custom_property_filter_replaces_the_default_match_mode(string deserializer)
    {
        Assert.Equal(["alpha"],
            await KeysAsync(deserializer, """ "key": { "value": "AL", "matchMode": "contains" } """));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task PrimeNg_short_comparison_match_modes(string deserializer)
    {
        Assert.Equal(["gamma"], await KeysAsync(deserializer, """ "rank": { "value": 2, "matchMode": "gt" } """));
        Assert.Equal(["abc", "gamma"], await KeysAsync(deserializer, """ "rank": { "value": 2, "matchMode": "gte" } """));
        Assert.Equal(["beta"], await KeysAsync(deserializer, """ "rank": { "value": 2, "matchMode": "lt" } """));
        Assert.Equal(["abc", "beta"], await KeysAsync(deserializer, """ "rank": { "value": 2, "matchMode": "lte" } """));
    }

    [Fact]
    public void And_combines_predicates_with_different_parameters()
    {
        Expression<Func<string, bool>> longer = s => s.Length > 1;
        Expression<Func<string, bool>> startsWithA = t => t.StartsWith('a');

        Func<string, bool> combined = longer.And(startsWithA).Compile();

        Assert.True(combined("ab"));
        Assert.False(combined("a"));
        Assert.False(combined("bb"));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task Json_number_compares_with_int_property(string deserializer)
    {
        Assert.Equal(["beta", "gamma"],
            await KeysAsync(deserializer, """ "languageId": { "value": 2, "matchMode": "lessThan" } """));
        Assert.Equal(["abc", "alpha"],
            await KeysAsync(deserializer, """ "languageId": { "value": 2, "matchMode": "equals" } """));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task Json_number_compares_with_nullable_int_property(string deserializer)
    {
        Assert.Equal(["abc", "gamma"],
            await KeysAsync(deserializer, """ "rank": { "value": 2, "matchMode": "greaterThanOrEqual" } """));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task Integral_json_number_with_decimal_point_is_accepted(string deserializer)
    {
        Assert.Equal(["abc", "alpha"],
            await KeysAsync(deserializer, """ "languageId": { "value": 2.0, "matchMode": "equals" } """));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task In_filter_with_json_array(string deserializer)
    {
        Assert.Equal(["abc", "beta"],
            await KeysAsync(deserializer, """ "rank": { "value": [1, 2], "matchMode": "in" } """));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task String_filter_still_works(string deserializer)
    {
        Assert.Equal(["abc", "alpha"],
            await KeysAsync(deserializer, """ "key": { "value": "a", "matchMode": "startsWith" } """));
    }

    [Theory]
    [InlineData(""" "languageId": { "value": "abc", "matchMode": "equals" } """)]
    [InlineData(""" "languageId": { "value": 1.5, "matchMode": "lessThan" } """)]
    [InlineData(""" "languageId": { "value": 1, "matchMode": "startsWith" } """)]
    [InlineData(""" "rank": { "value": "x", "matchMode": "in" } """)]
    public async Task Unconvertible_value_or_inapplicable_match_mode_returns_bad_request(string filters)
    {
        foreach (string deserializer in new[] { "newtonsoft", "stj", "stj-prime-converter" })
        {
            var result = await _db.Service.GetAllAsync(Parse(deserializer, filters), null);

            Assert.Equal(400, result.StatusCode);
            Assert.Equal("validation.datatable.invalid-filter-value", Assert.Single(result.Errors).ErrorKey);
        }
    }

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
            await KeysAsync(deserializer, """ "createdDate": { "value": "2026-03-01", "matchMode": "dateIs" } """));
        Assert.Equal(["abc", "alpha", "beta"],
            await KeysAsync(deserializer, """ "createdDate": { "value": "2026-03-01", "matchMode": "dateIsNot" } """));
        Assert.Equal(["alpha", "beta"],
            await KeysAsync(deserializer, """ "createdDate": { "value": "2026-03-01", "matchMode": "dateBefore" } """));
        Assert.Equal(["abc", "gamma"],
            await KeysAsync(deserializer, """ "createdDate": { "value": "2026-02-01", "matchMode": "dateAfter" } """));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task Legacy_is_match_mode_uses_exact_datetime(string deserializer)
    {
        Assert.Equal(Array.Empty<string>(),
            await KeysAsync(deserializer, """ "createdDate": { "value": "2026-03-01T00:00:00", "matchMode": "is" } """));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task DateIs_on_string_property_returns_bad_request(string deserializer)
    {
        var result = await _db.Service.GetAllAsync(
            Parse(deserializer, """ "key": { "value": "2026-03-01", "matchMode": "dateIs" } """), null);

        Assert.Equal(400, result.StatusCode);
        Assert.Equal("validation.datatable.invalid-filter-value", Assert.Single(result.Errors).ErrorKey);
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task Cleared_filter_with_unknown_match_mode_is_ignored(string deserializer)
    {
        Assert.Equal(["abc", "alpha", "beta", "gamma"],
            await KeysAsync(deserializer, """ "key": { "value": null, "matchMode": "fuzzy" } """));
    }

    [Fact]
    public void ConvertToConstraintsEnum_unknown_mode_returns_equals()
    {
        Assert.Equal(ExpressionConstraintsEnum.Equals, PrimeNgExtensions.ConvertToConstraintsEnum("fuzzy"));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task DateBefore_on_last_representable_day_returns_all_rows(string deserializer)
    {
        Assert.Equal(["abc", "alpha", "beta", "gamma"],
            await KeysAsync(deserializer, """ "createdDate": { "value": "9999-12-31", "matchMode": "dateBefore" } """));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task DateIs_on_last_representable_day_returns_no_rows(string deserializer)
    {
        Assert.Equal(Array.Empty<string>(),
            await KeysAsync(deserializer, """ "createdDate": { "value": "9999-12-31", "matchMode": "dateIs" } """));
    }

    [Theory]
    [MemberData(nameof(Deserializers))]
    public async Task DateAfter_on_last_representable_day_returns_no_rows(string deserializer)
    {
        Assert.Equal(Array.Empty<string>(),
            await KeysAsync(deserializer, """ "createdDate": { "value": "9999-12-31", "matchMode": "dateAfter" } """));
    }

    [Fact]
    public async Task DateIsNot_includes_rows_with_null_created_date()
    {
        _db.Context.Translations.Add(new Translation { Key = "delta", LanguageId = 3 });
        await _db.Context.SaveChangesAsync();

        Assert.Equal(["abc", "alpha", "beta", "delta"],
            await KeysAsync("stj", """ "createdDate": { "value": "2026-03-01", "matchMode": "dateIsNot" } """));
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

    [Fact]
    public async Task GetAll_with_null_filters_returns_all_rows()
    {
        var meta = System.Text.Json.JsonSerializer.Deserialize<BaseCrud.PrimeNg.PrimeTableMetaData>(
            """{"first":0,"rows":10,"filters":null}""")!;

        var result = await _db.Service.GetAllAsync(meta, null);

        Assert.True(result.IsSuccess);
        Assert.Equal(4, result.Result!.TotalItems);
    }
}
