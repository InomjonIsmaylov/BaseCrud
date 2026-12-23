using System.Linq.Expressions;
using BaseCrud;
using BaseCrud.Abstractions.Entities;
using BaseCrud.Abstractions.Expressions;
using BaseCrud.Abstractions.Mapping;
using BaseCrud.EntityFrameworkCore;
using BaseCrud.Entities;
using BaseCrud.Expressions;
using BaseCrud.Expressions.Filter;
using BaseCrud.PrimeNg;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace BaseCrud.Tests;

public class Translation : EntityBase
{
    public string Key { get; set; } = "";

    public int LanguageId { get; set; }

    public int? Rank { get; set; }

    public string? Value { get; set; }
}

public class TranslationDto : IDataTransferObject<Translation>
{
    public int Id { get; set; }

    public string Key { get; set; } = "";

    public int LanguageId { get; set; }
}

public sealed class TranslationMapping : IDtoMapping<Translation, TranslationDto>
{
    public Expression<Func<Translation, TranslationDto>> SelectExpression =>
        t => new TranslationDto { Id = t.Id, Key = t.Key, LanguageId = t.LanguageId };

    public Expression<Func<TranslationDto, Translation>> InsertMappingToEntity =>
        dto => new Translation { Key = dto.Key, LanguageId = dto.LanguageId };

    public Expression<Func<Translation, TranslationDto, Translation>> UpdateMappingToEntity =>
        (entity, dto) => new Translation { Id = entity.Id, Key = dto.Key, LanguageId = dto.LanguageId };
}

public class User
{
    public string FullName { get; set; } = "";
}

/// <summary>Custom Contains filter that ignores case, so tests can tell it apart from the default filter.</summary>
public sealed class UserFilters : IFilterExpression<User>
{
    public Func<FilterExpressions<User>, FilterExpressions<User>> FilterExpressions
        => filters => filters
            .ForProperty(u => u.FullName,
                propFilterBuilder: b => b
                    .HasFilter((u, value) => u.FullName.ToLower().Contains(value.ToLower()),
                        when: ExpressionConstraintsEnum.Contains));
}

/// <summary>Named rules and a case-insensitive Contains on Key used by GetAll tests.</summary>
public sealed class TranslationFilters : IFilterExpression<Translation>
{
    public Func<FilterExpressions<Translation>, FilterExpressions<Translation>> FilterExpressions
        => filters => filters
            .ForProperty(t => t.Key,
                propFilterBuilder: b => b
                    .HasFilter((t, value) => t.Key.ToLower().Contains(value.ToLower()),
                        when: ExpressionConstraintsEnum.Contains))
            .AddRule("ranked", t => t.Rank != null)
            .AddRule("languageTwo", t => t.LanguageId == 2)
            .AddRule<int>("minRank", (t, min) => t.Rank >= min)
            .AddRule<int>("maxRank", (t, max) => t.Rank <= max)
            .AddRule<RankRange>("rankBetween", (t, range) => t.Rank >= range.From && t.Rank <= range.To);
}

public sealed class RankRange
{
    public int From { get; set; }

    public int To { get; set; }
}

/// <summary>Global filter for another entity; declared first so a lookup that ignores the entity type picks it.</summary>
public sealed class NoteGlobalFilter : IGlobalFilterExpression<Note>
{
    public Expression<Func<Note, bool>> GlobalSearchExpression(string strSearch) => n => false;
}

public class Note : EntityBase;

public sealed class TranslationGlobalFilter : IGlobalFilterExpression<Translation>
{
    public Expression<Func<Translation, bool>> GlobalSearchExpression(string strSearch)
        => t => t.Key.Contains(strSearch);
}

/// <summary>Registers the test assembly's custom filters once for all test classes.</summary>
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

public class CaseClash
{
    public string Name { get; set; } = "";

    // ReSharper disable once InconsistentNaming
    public string NAME { get; set; } = "";

    public string Other { get; set; } = "";
}

public class TestDbContext(DbContextOptions<TestDbContext> options) : DbContext(options)
{
    public DbSet<Translation> Translations => Set<Translation>();
}

public class TranslationService(TestDbContext dbContext, IDtoMappingRegistry mappingRegistry)
    : BaseCrudService<Translation, TranslationDto, TranslationDto>(dbContext, mappingRegistry);

internal static class Meta
{
    public static PrimeTableMetaData Sort(string field, bool ascending = true)
        => new() { Rows = 100, SortField = field, SortOrder = ascending ? 1 : -1 };

    public static PrimeTableMetaData Filter(string field, string matchMode, object value)
        => new()
        {
            Rows = 100,
            Filters = new Dictionary<string, FilterMetadata>
            {
                [field] = new() { MatchMode = matchMode, Value = value }
            }
        };
}

/// <summary>Sqlite in-memory database seeded with translations, kept open for the lifetime of the test.</summary>
public sealed class TranslationDb : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public TranslationDb()
    {
        CustomFilters.EnsureRegistered();

        _connection.Open();

        Context = new TestDbContext(new DbContextOptionsBuilder<TestDbContext>().UseSqlite(_connection).Options);
        Context.Database.EnsureCreated();
        Context.Translations.AddRange(
            new Translation { Key = "beta", LanguageId = 1, Rank = 1, CreatedDate = new DateTime(2026, 1, 1) },
            new Translation { Key = "alpha", LanguageId = 2, CreatedDate = new DateTime(2026, 2, 1) },
            new Translation { Key = "gamma", LanguageId = 1, Rank = 3, CreatedDate = new DateTime(2026, 3, 1, 14, 30, 0) },
            new Translation { Key = "abc", LanguageId = 2, Rank = 2, CreatedDate = new DateTime(2026, 4, 1) });
        Context.SaveChanges();

        var registry = new DtoMappingRegistry();
        registry.Add(new TranslationMapping());

        Service = new TranslationService(Context, registry);
    }

    public TestDbContext Context { get; }

    public TranslationService Service { get; }

    public void Dispose()
    {
        Context.Dispose();
        _connection.Dispose();
    }
}
