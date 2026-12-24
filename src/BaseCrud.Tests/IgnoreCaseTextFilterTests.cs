using System.Text.Json;

namespace BaseCrud.Tests;

public sealed class IgnoreCaseTextFilterTests : IDisposable
{
    private readonly BookDb _db = new();

    public void Dispose() => _db.Dispose();

    private static async Task<string[]> TitlesAsync(BookService service, string field, string mode, object value)
    {
        var result = await service.GetAllAsync(Meta.Filter(field, mode, value), null);

        Assert.True(result.IsSuccess, string.Join(", ", result.Errors.Select(e => e.ErrorMessage)));

        return result.Result!.Items.Select(b => b.Title).ToArray();
    }

    [Theory]
    [InlineData("title", "equals", "DUNE", new[] { "Dune" })]
    [InlineData("title", "startsWith", "uLY", new[] { "Ulysses" })]
    [InlineData("title", "endsWith", "MA", new[] { "Emma" })]
    [InlineData("title", "notEquals", "DUNE", new[] { "Ulysses", "Emma", "Orphan" })]
    [InlineData("authorName", "contains", "NN", new[] { "Dune", "Emma" })]
    [InlineData("authorName", "equals", "bob", new[] { "Ulysses" })]
    public async Task Ignores_case_when_turned_on(string field, string mode, string value, string[] expected)
        => Assert.Equal(expected, await TitlesAsync(_db.IgnoreCaseService, field, mode, value));

    [Fact]
    public async Task Ignores_case_in_lists_when_turned_on()
    {
        JsonElement values = JsonSerializer.SerializeToElement(new[] { "DUNE", "emma" });

        Assert.Equal(["Dune", "Emma"], await TitlesAsync(_db.IgnoreCaseService, "title", "in", values));
        Assert.Equal(["Ulysses", "Orphan"], await TitlesAsync(_db.IgnoreCaseService, "title", "notIn", values));
    }

    [Fact]
    public async Task Does_not_affect_other_types()
        => Assert.Equal(["Dune"], await TitlesAsync(_db.IgnoreCaseService, "pages", "equals", 400));

    [Fact]
    public async Task Is_off_by_default()
    {
        Assert.False(new BaseCrudServiceOptions { Assemblies = [] }.IgnoreCaseInTextFilters);
        Assert.Empty(await TitlesAsync(_db.Service, "title", "equals", "DUNE"));
        Assert.Empty(await TitlesAsync(_db.Service, "authorName", "equals", "bob"));
    }

    [Fact]
    public async Task Can_be_turned_on_for_all_services()
    {
        BaseCrudServiceOptions original = BaseCrudEntry.Options;
        BaseCrudEntry.AddBaseCrudCore([], original with { IgnoreCaseInTextFilters = true });

        try
        {
            Assert.Equal(["Dune"], await TitlesAsync(_db.Service, "title", "equals", "DUNE"));
        }
        finally
        {
            BaseCrudEntry.AddBaseCrudCore([], original);
        }
    }
}
