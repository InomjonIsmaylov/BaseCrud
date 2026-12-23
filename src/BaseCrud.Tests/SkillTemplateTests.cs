using System.Reflection;
using BaseCrud;
using BaseCrud.Abstractions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.DependencyInjection;

namespace BaseCrud.Tests;

/// <summary>Compiles skills/basecrud/templates/*.cs.txt the way a consumer web project would.</summary>
public class SkillTemplateTests
{
    // Mirrors the implicit usings of Microsoft.NET.Sdk.Web projects.
    private const string ImplicitUsings = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Net.Http;
        global using System.Net.Http.Json;
        global using System.Threading;
        global using System.Threading.Tasks;
        global using Microsoft.AspNetCore.Builder;
        global using Microsoft.AspNetCore.Hosting;
        global using Microsoft.AspNetCore.Http;
        global using Microsoft.AspNetCore.Routing;
        global using Microsoft.Extensions.Configuration;
        global using Microsoft.Extensions.DependencyInjection;
        global using Microsoft.Extensions.Hosting;
        global using Microsoft.Extensions.Logging;
        """;

    private const string DbContextSource = """
        using Microsoft.EntityFrameworkCore;

        namespace Sample;

        public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
        {
            public DbSet<Product> Products => Set<Product>();
        }
        """;

    public static TheoryData<string> Keys => ["int", "Guid"];

    private static readonly string[] ExpectedTemplateFiles =
    [
        "Controller.cs.txt",
        "DtoMappings.cs.txt",
        "Dtos.cs.txt",
        "Entity.cs.txt",
        "IService.cs.txt",
        "MinimalApiEndpoints.cs.txt",
        "Service.cs.txt",
        "ServiceResultHttpExtensions.cs.txt",
        "UserProfile.cs.txt"
    ];

    [Fact]
    public void Skill_templates_directory_contains_exact_expected_files()
    {
        string templatesDir = Path.Combine(FindRepoRoot(), "skills", "basecrud", "templates");
        string[] actual = Directory.GetFiles(templatesDir, "*.cs.txt")
            .Select(path => Path.GetFileName(path)!)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(ExpectedTemplateFiles.Order(StringComparer.Ordinal), actual);
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void Templates_compile_and_pass_startup_mapping_validation(string key)
    {
        Assembly assembly = Compile(key);

        var services = new ServiceCollection();
        services.AddBaseCrudService(new BaseCrudServiceOptions { Assemblies = [assembly] });

        Assert.Contains(services, d => d.ServiceType.Name == "IProductService"
                                       && d.ImplementationType?.Name == "ProductService");
    }

    [Fact]
    public void Parallel_registrations_on_separate_service_collections_stay_separate()
    {
        Assembly assembly = Compile("int");
        ServiceCollection[] collections = Enumerable.Range(0, 16).Select(_ => new ServiceCollection()).ToArray();

        Parallel.ForEach(collections, services =>
            services.AddBaseCrudService(new BaseCrudServiceOptions { Assemblies = [assembly] }));

        Assert.All(collections, services =>
        {
            Assert.Single(services, d => d.ServiceType.Name == "IProductService");
            Assert.Single(services, d => d.ServiceType.Name == "IDtoMappingRegistry");
        });
    }

    private static Assembly Compile(string key)
    {
        string templates = Path.Combine(FindRepoRoot(), "skills", "basecrud", "templates");

        IEnumerable<string> sources = Directory.GetFiles(templates, "*.cs.txt")
            .Select(path => Render(File.ReadAllText(path), key))
            .Append(DbContextSource)
            .Append(ImplicitUsings);

        var parseOptions = new CSharpParseOptions(LanguageVersion.Latest);

        CSharpCompilation compilation = CSharpCompilation.Create(
            $"SkillTemplates_{key}",
            sources.Select(source => CSharpSyntaxTree.ParseText(source, parseOptions)),
            References(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));

        using var stream = new MemoryStream();
        var emitted = compilation.Emit(stream);

        Assert.True(emitted.Success, string.Join(Environment.NewLine,
            emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));

        return Assembly.Load(stream.ToArray());
    }

    private static string Render(string template, string key) => template
        .Replace("{{Namespace}}", "Sample")
        .Replace("{{Entities}}", "Products")
        .Replace("{{Entity}}", "Product")
        .Replace("{{Key}}", key)
        .Replace("{{UserKey}}", "int")
        .Replace("{{DbContext}}", "AppDbContext");

    private static IEnumerable<MetadataReference> References()
    {
        IEnumerable<string> platform = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator);

        IEnumerable<string> loaded = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && a.Location.Length > 0)
            .Select(a => a.Location);

        return platform.Concat(loaded)
            .DistinctBy(Path.GetFileName)
            .Select(path => MetadataReference.CreateFromFile(path));
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "skills", "basecrud")))
                return dir.FullName;
        }

        throw new DirectoryNotFoundException("skills/basecrud not found above " + AppContext.BaseDirectory);
    }
}