using System.Linq.Expressions;
using BaseCrud.Abstractions.Expressions;

namespace WebTester.Models;

public sealed class CityMappings : IDtoMapping<City, CityDto>
{
    public Expression<Func<City, CityDto>> SelectExpression =>
        c => new CityDto
        {
            Id = c.Id,
            Name = c.Name,
            Population = c.Population,
            CountryCode = c.Country != null ? c.Country.Code : "",
            CountryName = c.Country != null ? c.Country.Name : "",
            Label = (c.Country != null ? c.Country.Code : "") + "." + c.Name
        };

    public Expression<Func<CityDto, City>> InsertMappingToEntity =>
        dto => new City { Name = dto.Name, Population = dto.Population };

    public Expression<Func<City, CityDto, City>> UpdateMappingToEntity =>
        (entity, dto) => new City
        {
            Id = entity.Id,
            Name = dto.Name,
            Population = dto.Population,
            Active = entity.Active
        };
}
