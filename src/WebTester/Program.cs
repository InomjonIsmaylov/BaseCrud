using System.Reflection;
using BaseCrud;
using BaseCrud.Abstractions;
using BaseCrud.PrimeNg;
using Microsoft.EntityFrameworkCore;
using WebTester.DataBase;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.Converters.Add(new FilterMetadataConverter());
        o.JsonSerializerOptions.Converters.Add(new PrimeTableMetaConverter());
    })
    .AddNewtonsoftJson();

builder.Services.AddOpenApiDocument();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    if (!builder.Environment.IsDevelopment())
        return;

    string xmlPath = Path.Combine(AppContext.BaseDirectory,
        $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");

    Console.WriteLine("Include xml");

    Console.WriteLine(xmlPath);

    Console.WriteLine(builder.Environment.EnvironmentName);

    options.IncludeXmlComments(xmlPath);
});
builder.Services.AddDbContext<AppDbContext>();
builder.Services.AddDbContext<CityDbContext>(o => o.UseSqlite(CityDbContext.ConnectionString));
builder.Logging.SetMinimumLevel(LogLevel.Debug).AddConsole();

builder.Services.AddBaseCrudService(new BaseCrudServiceOptions
{
    Assemblies = [Assembly.GetExecutingAssembly()],
    IgnoreCaseInTextFilters = builder.Configuration.GetValue<bool>("BaseCrud:IgnoreCaseInTextFilters")
});

var app = builder.Build();

CityDbContext.Recreate(app.Services);

app.Use(async (context, next)=>
{
    try
    {
        await next();
    }
    catch (Exception e)
    {
        Console.WriteLine(e);

        await context.Response.WriteAsJsonAsync(new
        {
            ErrorMessage = e.Message,
            ErrorKey = "server_error"
        });
    }
});

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI();
}

Console.WriteLine(builder.Environment.EnvironmentName);

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
