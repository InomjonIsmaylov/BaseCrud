using BaseCrud.Abstractions.Mapping;
using BaseCrud.EntityFrameworkCore;
using BaseCrud.EntityFrameworkCore.Services;
using WebTester.DataBase;
using WebTester.Models;

namespace WebTester.Services;

public interface ICityService : IEfCrudService<City, CityDto, CityDto>;

public class CityService(CityDbContext dbContext, IDtoMappingRegistry mappingRegistry)
    : BaseCrudService<City, CityDto, CityDto>(dbContext, mappingRegistry), ICityService;
