using BaseCrud.PrimeNg;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BaseCrud.Tests;

public sealed class MvcBindingTests
{
    [Fact]
    public async Task Unknown_match_mode_reaches_controller_action()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddControllers().AddApplicationPart(typeof(PrimeTableMetaDataController).Assembly);
        builder.Logging.ClearProviders();
        await using var app = builder.Build();
        app.MapControllers();
        await app.StartAsync();

        using var http = new HttpClient();
        string body = """{ "first": 0, "rows": 10, "sortField": "key", "sortOrder": 1, "filters": { "key": { "value": "a", "matchMode": "fuzzy" } } }""";
        var response = await http.PostAsync(app.Urls.First() + "/prime-table-meta",
            new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
        string text = await response.Content.ReadAsStringAsync();

        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {text}");
        Assert.Contains("reached", text);
    }
}

[ApiController, Route("prime-table-meta")]
public sealed class PrimeTableMetaDataController : ControllerBase
{
    [HttpPost]
    public IActionResult Post([FromBody] PrimeTableMetaData meta) => Ok("reached");
}
