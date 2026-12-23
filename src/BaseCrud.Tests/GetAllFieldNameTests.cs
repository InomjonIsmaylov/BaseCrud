using BaseCrud.Errors;
using BaseCrud.Errors.Keys;

namespace BaseCrud.Tests;

public sealed class GetAllFieldNameTests : IDisposable
{
    private readonly TranslationDb _db = new();

    public void Dispose() => _db.Dispose();

    [Theory]
    [InlineData("key")]
    [InlineData("Key")]
    [InlineData("KEY")]
    public async Task GetAll_sorts_by_key_in_any_case(string field)
    {
        var asc = await _db.Service.GetAllAsync(Meta.Sort(field), null);
        var desc = await _db.Service.GetAllAsync(Meta.Sort(field, ascending: false), null);

        Assert.True(asc.IsSuccess);
        Assert.Equal(["abc", "alpha", "beta", "gamma"], asc.Result!.Items.Select(t => t.Key));
        Assert.Equal(["gamma", "beta", "alpha", "abc"], desc.Result!.Items.Select(t => t.Key));
    }

    [Fact]
    public async Task GetAll_filters_by_camel_case_names()
    {
        var byKey = await _db.Service.GetAllAsync(Meta.Filter("key", "startsWith", "a"), null);
        var byLanguage = await _db.Service.GetAllAsync(Meta.Filter("languageId", "equals", 1), null);

        Assert.Equal(["alpha", "abc"], byKey.Result!.Items.Select(t => t.Key));
        Assert.Equal(2, byKey.Result.TotalItems);
        Assert.Equal(["beta", "gamma"], byLanguage.Result!.Items.Select(t => t.Key));
    }

    [Fact]
    public async Task GetAll_with_unknown_sort_field_returns_bad_request()
    {
        var result = await _db.Service.GetAllAsync(Meta.Sort("nope"), null);

        Assert.Equal(400, result.StatusCode);
        ServiceError error = Assert.Single(result.Errors);
        Assert.Equal(ErrorKeys.Validation.Datatable.InvalidSortField, error.ErrorKey);
        Assert.Equal("validation.datatable.invalid-sort-field", error.ErrorKey);
    }

    [Fact]
    public async Task GetAll_with_unknown_filter_field_returns_bad_request()
    {
        var result = await _db.Service.GetAllAsync(Meta.Filter("nope", "equals", "x"), null);

        Assert.Equal(400, result.StatusCode);
        ServiceError error = Assert.Single(result.Errors);
        Assert.Equal("validation.datatable.invalid-filter-field", error.ErrorKey);
    }
}
