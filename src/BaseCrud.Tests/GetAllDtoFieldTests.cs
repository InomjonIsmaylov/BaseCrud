using System.Linq.Expressions;
using System.Text.Json;
using System.Text.Json.Serialization;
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

/// <summary>Fields that exist only in the DTO mapping (navigation or computed) can be filtered and sorted.</summary>
public sealed class GetAllDtoFieldTests : IDisposable
{
    private readonly BookDb _db = new();

    public void Dispose() => _db.Dispose();

    private async Task<string[]> TitlesAsync(PrimeTableMetaData meta)
    {
        var result = await _db.Service.GetAllAsync(meta, null);

        Assert.True(result.IsSuccess, string.Join(", ", result.Errors.Select(e => e.ErrorMessage)));

        return result.Result!.Items.Select(b => b.Title).ToArray();
    }

    [Theory]
    [InlineData("authorName")]
    [InlineData("AuthorName")]
    [InlineData("AUTHORNAME")]
    public async Task Filters_by_navigation_field_in_any_case(string field)
        => Assert.Equal(["Dune", "Emma"], await TitlesAsync(Meta.Filter(field, "equals", "Ann")));

    [Theory]
    [InlineData("contains", "nn", new[] { "Dune", "Emma" })]
    [InlineData("startsWith", "Bo", new[] { "Ulysses" })]
    [InlineData("endsWith", "ob", new[] { "Ulysses" })]
    [InlineData("notEquals", "Ann", new[] { "Ulysses", "Orphan" })]
    public async Task Navigation_field_supports_text_match_modes(string mode, string value, string[] expected)
        => Assert.Equal(expected, await TitlesAsync(Meta.Filter("authorName", mode, value)));

    [Fact]
    public async Task Navigation_field_supports_in()
        => Assert.Equal(
            ["Dune", "Ulysses", "Emma"],
            await TitlesAsync(Meta.Filter("authorName", "in", JsonSerializer.SerializeToElement(new[] { "Ann", "Bob" }))));

    [Fact]
    public async Task Filters_by_computed_fields_with_value_conversion()
    {
        Assert.Equal(["Ulysses"], await TitlesAsync(Meta.Filter("label", "equals", "Bob: Ulysses")));
        Assert.Equal(["Ulysses"], await TitlesAsync(Meta.Filter("isLong", "equals", JsonSerializer.SerializeToElement(true))));
        Assert.Equal(["Dune", "Emma"], await TitlesAsync(Meta.Filter("authorBorn", "dateIs", "1950-05-01")));
    }

    [Fact]
    public async Task Combines_dto_and_entity_filters()
    {
        PrimeTableMetaData meta = Meta.Filter("authorName", "equals", "Ann");
        meta.Filters["title"] = new FilterMetadata { MatchMode = "startsWith", Value = "E" };

        Assert.Equal(["Emma"], await TitlesAsync(meta));
    }

    [Fact]
    public async Task Sorts_by_dto_fields_with_id_as_tie_breaker()
    {
        Assert.Equal(["Orphan", "Dune", "Emma", "Ulysses"], await TitlesAsync(Meta.Sort("authorName")));
        Assert.Equal(["Ulysses", "Dune", "Emma", "Orphan"], await TitlesAsync(Meta.Sort("authorName", ascending: false)));
        Assert.Equal(["Dune", "Emma", "Orphan", "Ulysses"], await TitlesAsync(Meta.Sort("isLong")));
    }

    [Fact]
    public async Task Entity_property_wins_over_dto_field_with_the_same_name()
        => Assert.Equal(["Emma"], await TitlesAsync(Meta.Filter("pages", "equals", 100)));

    [Fact]
    public async Task Uses_the_mapping_of_the_requested_result_type()
    {
        var known = await _db.Service.GetAllAsync<BookBriefDto>(Meta.Filter("writer", "equals", "Bob"), null);
        var unknown = await _db.Service.GetAllAsync<BookBriefDto>(Meta.Filter("authorName", "equals", "Bob"), null);

        Assert.Equal("Bob", Assert.Single(known.Result!.Items).Writer);
        Assert.Equal(400, unknown.StatusCode);
    }

    [Theory]
    [InlineData("nope")]
    [InlineData("tags")] // collection
    [InlineData("secret")] // [JsonIgnore]
    [InlineData("unmapped")] // on the DTO, not in the mapping
    public async Task Fields_that_can_not_be_queried_return_bad_request(string field)
    {
        var filter = await _db.Service.GetAllAsync(Meta.Filter(field, "equals", "x"), null);
        var sort = await _db.Service.GetAllAsync(Meta.Sort(field), null);

        Assert.Equal(400, filter.StatusCode);
        Assert.Equal("validation.datatable.invalid-filter-field", Assert.Single(filter.Errors).ErrorKey);
        Assert.Equal(400, sort.StatusCode);
        Assert.Equal("validation.datatable.invalid-sort-field", Assert.Single(sort.Errors).ErrorKey);
    }

    [Fact]
    public async Task Value_that_does_not_fit_a_dto_field_returns_bad_request()
    {
        var result = await _db.Service.GetAllAsync(Meta.Filter("isLong", "equals", "abc"), null);

        Assert.Equal(400, result.StatusCode);
        Assert.Equal("validation.datatable.invalid-filter-value", Assert.Single(result.Errors).ErrorKey);
    }

    [Fact]
    public async Task Custom_filters_work_for_an_entity_with_required_members()
        => Assert.Equal(["Emma"], await TitlesAsync(Meta.Filter("title", "contains", "EMM")));
}

public class Author : EntityBase
{
    public string Name { get; set; } = "";

    public DateTime Born { get; set; }
}

public class Book : EntityBase
{
    public required string Title { get; set; }

    public int Pages { get; set; }

    public Author? Author { get; set; }
}

public class BookDto : IDataTransferObject<Book>
{
    public int Id { get; set; }

    public string Title { get; set; } = "";

    /// <summary>Deliberately mapped to something else than <see cref="Book.Pages"/>.</summary>
    public int Pages { get; set; }

    public string AuthorName { get; set; } = "";

    public DateTime? AuthorBorn { get; set; }

    public string Label { get; set; } = "";

    public bool IsLong { get; set; }

    public List<string> Tags { get; set; } = [];

    [JsonIgnore]
    public string Secret { get; set; } = "";

    public string? Unmapped { get; set; }
}

public class BookBriefDto : IDataTransferObject<Book>
{
    public int Id { get; set; }

    public string Writer { get; set; } = "";
}

public sealed class BookMapping : IDtoMapping<Book, BookDto>, IDtoMapping<Book, BookBriefDto>
{
    Expression<Func<Book, BookDto>> IDtoMapping<Book, BookDto, int>.SelectExpression =>
        b => new BookDto
        {
            Id = b.Id,
            Title = b.Title,
            Pages = b.Pages + 1,
            AuthorName = b.Author != null ? b.Author.Name : "",
            AuthorBorn = b.Author != null ? b.Author.Born : null,
            Label = b.Author!.Name + ": " + b.Title,
            IsLong = b.Pages > 500,
            Tags = new List<string> { b.Title },
            Secret = b.Title,
        };

    Expression<Func<BookDto, Book>> IDtoMapping<Book, BookDto, int>.InsertMappingToEntity =>
        d => new Book { Title = d.Title };

    Expression<Func<Book, BookDto, Book>> IDtoMapping<Book, BookDto, int>.UpdateMappingToEntity =>
        (b, d) => new Book { Id = b.Id, Title = d.Title };

    Expression<Func<Book, BookBriefDto>> IDtoMapping<Book, BookBriefDto, int>.SelectExpression =>
        b => new BookBriefDto { Id = b.Id, Writer = b.Author!.Name };

    Expression<Func<BookBriefDto, Book>> IDtoMapping<Book, BookBriefDto, int>.InsertMappingToEntity =>
        d => new Book { Title = "" };

    Expression<Func<Book, BookBriefDto, Book>> IDtoMapping<Book, BookBriefDto, int>.UpdateMappingToEntity =>
        (b, d) => new Book { Id = b.Id, Title = b.Title };
}

/// <summary><see cref="Book"/> has a required member, so it can not satisfy a <c>new()</c> constraint.</summary>
public sealed class BookFilters : IFilterExpression<Book>
{
    public Func<FilterExpressions<Book>, FilterExpressions<Book>> FilterExpressions
        => filters => filters
            .ForProperty(b => b.Title, p => p
                .HasFilter((b, value) => b.Title.ToLower().Contains(value.ToLower()), ExpressionConstraintsEnum.Contains));
}

/// <summary>Turns on case-insensitive text filters for one service.</summary>
public class IgnoreCaseBookService(BookDbContext dbContext, IDtoMappingRegistry mappingRegistry)
    : BookService(dbContext, mappingRegistry)
{
    protected override bool IgnoreCaseInTextFilters => true;
}

public class BookDbContext(DbContextOptions<BookDbContext> options) : DbContext(options)
{
    public DbSet<Book> Books => Set<Book>();
}

public class BookService(BookDbContext dbContext, IDtoMappingRegistry mappingRegistry)
    : BaseCrudService<Book, BookDto, BookDto>(dbContext, mappingRegistry);

public sealed class BookDb : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    private readonly BookDbContext _context;

    public BookDb()
    {
        CustomFilters.EnsureRegistered();

        _connection.Open();
        _context = new BookDbContext(new DbContextOptionsBuilder<BookDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();

        var ann = new Author { Name = "Ann", Born = new DateTime(1950, 5, 1, 8, 0, 0) };
        var bob = new Author { Name = "Bob", Born = new DateTime(1960, 6, 2) };

        // Saved one by one so ids follow this order.
        foreach (Book book in new[]
                 {
                     new Book { Title = "Dune", Pages = 400, Author = ann },
                     new Book { Title = "Ulysses", Pages = 700, Author = bob },
                     new Book { Title = "Emma", Pages = 100, Author = ann },
                     new Book { Title = "Orphan", Pages = 99 },
                 })
        {
            _context.Books.Add(book);
            _context.SaveChanges();
        }

        var registry = new DtoMappingRegistry();
        registry.Add<Book, BookDto, int>(new BookMapping());
        registry.Add<Book, BookBriefDto, int>(new BookMapping());

        Service = new BookService(_context, registry);
        IgnoreCaseService = new IgnoreCaseBookService(_context, registry);
    }

    public BookService Service { get; }

    public BookService IgnoreCaseService { get; }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }
}
