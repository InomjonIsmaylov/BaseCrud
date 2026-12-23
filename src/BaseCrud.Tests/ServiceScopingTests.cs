using BaseCrud.PrimeNg;
using Microsoft.EntityFrameworkCore;

namespace BaseCrud.Tests;

public sealed class ServiceScopingTests : IDisposable
{
    private readonly TranslationDb _db = new();

    public void Dispose() => _db.Dispose();

    private int IdOf(string key) => _db.Context.Translations.AsNoTracking().Single(t => t.Key == key).Id;

    private bool IsActive(string key) => _db.Context.Translations.AsNoTracking().Single(t => t.Key == key).Active;

    [Fact]
    public async Task Global_filter_uses_the_entitys_global_filter_expression()
    {
        var result = await _db.Service.GetAllAsync(
            new PrimeTableMetaData { Rows = 10, SortField = "key", SortOrder = 1, GlobalFilter = "ph" }, null);

        Assert.True(result.IsSuccess);
        Assert.Equal(["alpha"], result.Result!.Items.Select(t => t.Key));
    }

    [Fact]
    public async Task Deactivate_outside_custom_action_scope_returns_not_found()
    {
        int id = IdOf("alpha");

        var result = await _db.Service.DeactivateByIdAsync(id, null,
            customAction: ctx => ValueTask.FromResult(ctx.Queryable.Where(t => t.LanguageId == 1)));

        Assert.Equal(404, result.StatusCode);
        Assert.True(IsActive("alpha"));
    }

    [Fact]
    public async Task Deactivate_of_deactivated_row_outside_scope_returns_not_found()
    {
        int id = IdOf("alpha");
        Assert.True((await _db.Service.DeactivateByIdAsync(id, null)).IsSuccess);

        var result = await _db.Service.DeactivateByIdAsync(id, null,
            customAction: ctx => ValueTask.FromResult(ctx.Queryable.Where(t => t.LanguageId == 1)));

        Assert.Equal(404, result.StatusCode);
    }

    [Fact]
    public async Task Deactivate_inside_custom_action_scope_succeeds()
    {
        int id = IdOf("beta");

        var result = await _db.Service.DeactivateByIdAsync(id, null,
            customAction: ctx => ValueTask.FromResult(ctx.Queryable.Where(t => t.LanguageId == 1)));

        Assert.True(result.IsSuccess);
        Assert.False(IsActive("beta"));
    }
}
