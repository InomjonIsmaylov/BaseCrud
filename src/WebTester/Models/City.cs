using BaseCrud.Abstractions.Entities;
using BaseCrud.Entities;
using BaseCrud.Expressions.Filter;

namespace WebTester.Models;

/// <summary>Has a related entity and <c>required</c> members, unlike <see cref="WeatherForecast"/>.</summary>
public class City : EntityBase
{
    public required string Name { get; set; }

    public int Population { get; set; }

    public Country? Country { get; set; }
}

public class Country : EntityBase
{
    public required string Code { get; set; }

    public required string Name { get; set; }
}

public class CityFilters : IFilterExpression<City>
{
    public Func<FilterExpressions<City>, FilterExpressions<City>> FilterExpressions
        => builder => builder.AddRule("is_big", c => c.Population > 1_000_000);
}

/// <summary>
/// <c>CountryCode</c>, <c>CountryName</c> and <c>Label</c> are not properties of <see cref="City"/>;
/// they can be filtered and sorted because <see cref="CityMappings"/> maps them.
/// </summary>
public class CityDto : IDataTransferObject<City>
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public int Population { get; set; }

    public string CountryCode { get; set; } = "";

    public string CountryName { get; set; } = "";

    public string Label { get; set; } = "";
}
