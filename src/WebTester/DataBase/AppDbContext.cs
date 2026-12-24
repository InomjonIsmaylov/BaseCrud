using Microsoft.EntityFrameworkCore;
using WebTester.Models;

namespace WebTester.DataBase;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<WeatherForecast> WeatherForecasts { get; set; }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        if (!optionsBuilder.IsConfigured)
            optionsBuilder.UseSqlite("Data Source=WebTester.db");

        base.OnConfiguring(optionsBuilder);
    }
}
