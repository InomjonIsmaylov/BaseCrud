using BaseCrud.Abstractions.Entities;
using BaseCrud.PrimeNg;
using Microsoft.AspNetCore.Mvc;
using WebTester.Models;
using WebTester.Services;

namespace WebTester.Controllers;

public class CityController(ICityService service) : BaseController
{
    /// <summary>
    /// Filters and sorts by entity properties and by DTO fields such as <c>countryCode</c>
    /// </summary>
    [HttpPost("[action]")]
    public Task<ActionResult<QueryResult<CityDto>?>> GetAll(PrimeTableMetaData metaData)
        => FromServiceResult(service.GetAllAsync(metaData, UserProfile));
}
