using BaseCrud.Expressions;
using BaseCrud.PrimeNg;

namespace BaseCrud.Tests;

public class ExpressionBuilderFieldNameTests
{
    static ExpressionBuilderFieldNameTests()
    {
        CustomFilters.EnsureRegistered();
    }

    private static readonly Translation[] Translations =
    [
        new() { Id = 1, Key = "beta", LanguageId = 1 },
        new() { Id = 2, Key = "alpha", LanguageId = 2 },
        new() { Id = 3, Key = "gamma", LanguageId = 1 },
        new() { Id = 4, Key = "abc", LanguageId = 2 }
    ];

    private static readonly User[] Users =
    [
        new() { FullName = "Carol Smith" },
        new() { FullName = "Alice Jones" },
        new() { FullName = "Bob Brown" }
    ];

    private readonly ExpressionBuilder<Translation> _translations = new();

    [Theory]
    [InlineData("key")]
    [InlineData("Key")]
    [InlineData("KEY")]
    public void Sort_ascending_by_key_in_any_case(string field)
    {
        string[] keys = _translations
            .BuildSortingExpression(Translations.AsQueryable(), Meta.Sort(field).SortingExpressionMetaData)
            .Select(t => t.Key)
            .ToArray();

        Assert.Equal(["abc", "alpha", "beta", "gamma"], keys);
    }

    [Theory]
    [InlineData("key")]
    [InlineData("Key")]
    [InlineData("KEY")]
    public void Sort_descending_by_key_in_any_case(string field)
    {
        string[] keys = _translations
            .BuildSortingExpression(Translations.AsQueryable(), Meta.Sort(field, ascending: false).SortingExpressionMetaData)
            .Select(t => t.Key)
            .ToArray();

        Assert.Equal(["gamma", "beta", "alpha", "abc"], keys);
    }

    [Fact]
    public void Sort_by_camel_case_multi_word_name()
    {
        string[] names = new ExpressionBuilder<User>()
            .BuildSortingExpression(Users.AsQueryable(), Meta.Sort("fullName").SortingExpressionMetaData)
            .Select(u => u.FullName)
            .ToArray();

        Assert.Equal(["Alice Jones", "Bob Brown", "Carol Smith"], names);
    }

    [Theory]
    [InlineData("key", "startsWith", "a", new[] { "alpha", "abc" })]
    [InlineData("key", "contains", "mm", new[] { "gamma" })]
    [InlineData("key", "equals", "beta", new[] { "beta" })]
    [InlineData("Key", "startsWith", "a", new[] { "alpha", "abc" })]
    public void Filter_by_key_in_any_case(string field, string matchMode, string value, string[] expected)
    {
        string[] keys = _translations
            .BuildFilterExpression(Translations.AsQueryable(), Meta.Filter(field, matchMode, value))
            .Select(t => t.Key)
            .ToArray();

        Assert.Equal(expected, keys);
    }

    [Fact]
    public void Filter_by_camel_case_multi_word_name()
    {
        string[] keys = _translations
            .BuildFilterExpression(Translations.AsQueryable(), Meta.Filter("languageId", "equals", 2))
            .Select(t => t.Key)
            .ToArray();

        Assert.Equal(["alpha", "abc"], keys);
    }

    [Fact]
    public void Camel_case_filter_name_still_uses_registered_custom_filter()
    {
        // The default Contains is case-sensitive; only the custom UserFilters predicate matches "ALICE".
        string[] names = new ExpressionBuilder<User>()
            .BuildFilterExpression(Users.AsQueryable(), Meta.Filter("fullName", "contains", "ALICE"))
            .Select(u => u.FullName)
            .ToArray();

        Assert.Equal(["Alice Jones"], names);
    }

    [Fact]
    public void Unknown_sort_field_throws()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            _translations.BuildSortingExpression(Translations.AsQueryable(), Meta.Sort("nope").SortingExpressionMetaData));

        Assert.Contains("nope", ex.Message);
    }

    [Fact]
    public void Unknown_filter_field_throws()
    {
        Assert.Throws<ArgumentException>(() =>
            _translations.BuildFilterExpression(Translations.AsQueryable(), Meta.Filter("nope", "equals", "x")));
    }

    [Fact]
    public void Unknown_filter_match_mode_throws()
    {
        PrimeTableMetaData meta = Meta.Filter("key", "fuzzy", "a");

        Assert.Throws<InvalidFilterValueException>(() =>
            _translations.BuildFilterExpression(Translations.AsQueryable(), meta).ToArray());
    }

    [Fact]
    public void Unknown_field_passed_directly_to_BuildSortExpression_throws()
    {
        Assert.Throws<ArgumentException>(() => _translations.BuildSortExpression("nope"));
    }

    [Theory]
    [InlineData("Name", "Name")]
    [InlineData("NAME", "NAME")]
    [InlineData("other", "Other")]
    public void Exact_case_wins_when_properties_differ_only_by_case(string field, string expected)
    {
        Assert.True(new ExpressionBuilder<CaseClash>().TryResolveProperty(field, out var property));
        Assert.Equal(expected, property.Name);
    }

    [Theory]
    [InlineData("name")]
    [InlineData("nAmE")]
    public void Name_matching_several_properties_only_by_ignoring_case_is_unresolvable(string field)
    {
        Assert.False(new ExpressionBuilder<CaseClash>().TryResolveProperty(field, out _));
    }
}
