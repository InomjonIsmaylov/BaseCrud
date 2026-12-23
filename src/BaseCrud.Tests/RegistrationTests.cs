namespace BaseCrud.Tests;

public sealed class RegistrationTests
{
    [Fact]
    public async Task Scanning_the_same_assembly_again_in_one_process_is_allowed()
    {
        CustomFilters.EnsureRegistered();

        BaseCrudEntry.AddBaseCrudCore(
            [typeof(TranslationFilters).Assembly],
            new BaseCrudServiceOptions { Assemblies = [typeof(TranslationFilters).Assembly] });

        using var db = new TranslationDb();
        var result = await db.Service.GetAllAsync(
            new PrimeNg.PrimeTableMetaData
            {
                First = 0,
                Rows = 10,
                Filters = new() { ["ranked"] = new PrimeNg.FilterMetadata { Value = null, MatchMode = "rule" } }
            }, null);

        Assert.True(result.IsSuccess);
    }
}
