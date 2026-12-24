using Microsoft.EntityFrameworkCore;
using WebTester.Models;

namespace WebTester.DataBase;

/// <summary>Sample data in the output folder, recreated on every start; WebTester.db is not touched.</summary>
public class CityDbContext(DbContextOptions<CityDbContext> options) : DbContext(options)
{
    public static string ConnectionString =>
        $"Data Source={Path.Combine(AppContext.BaseDirectory, "WebTester.Cities.db")}";

    public DbSet<City> Cities => Set<City>();

    public static void Recreate(IServiceProvider services)
    {
        using IServiceScope scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<CityDbContext>();

        context.Database.EnsureDeleted();
        context.Database.EnsureCreated();

        var uz = new Country { Code = "uz", Name = "Uzbekistan" };
        var de = new Country { Code = "de", Name = "Germany" };

        context.Cities.AddRange(
            new City { Id = 1, Name = "Tashkent", Population = 2_900_000, Country = uz },
            new City { Id = 2, Name = "Berlin", Population = 3_700_000, Country = de },
            new City { Id = 3, Name = "Samarkand", Population = 550_000, Country = uz },
            new City { Id = 4, Name = "Atlantis", Population = 0 });
        context.SaveChanges();
    }
}
