# Add CRUD for an entity

## When to use

The user asks to add CRUD or an API for entity **X** (list/query, get-by-id, insert, update, patch, soft delete).

## Steps

**Prerequisites** (once per project, before entity scaffolding):

- Reuse an existing `CurrentUser` or copy `templates/UserProfile.cs.txt`; set `{{UserKey}}` to match service `TUserKey`.
- Reuse or copy `templates/ServiceResultHttpExtensions.cs.txt` once per project; add `using`s if its namespace differs from your endpoints/controllers.
- Confirm authentication and authorization are configured per `references/setup.md`. Endpoint templates use `[Authorize]` and `.RequireAuthorization()`.

0. **Pick the key type** → placeholder `{{Key}}` (`int`, `long`, `Guid`, or any `struct` implementing `IEquatable<T>`). Templates use the five-parameter form `BaseCrudService<TEntity, TDto, TDtoFull, TKey, TUserKey>`, which works for every key. Shorter overloads exist when `TKey` and `TUserKey` are `int` (`EntityBase`, `IDataTransferObject<TEntity>`, `IDtoMapping<TEntity, TDto>`, `IEfCrudService<TEntity, TDto, TDtoFull>`, `BaseCrudService<TEntity, TDto, TDtoFull>`). Match what the project already uses.

1. **Entity** — from `templates/Entity.cs.txt` (`EntityBase<{{Key}}>`: `Id`, `Active`, `CreatedBy`, `CreatedDate`, `LastModifiedBy`, `LastModifiedDate` plus your fields).

2. **DTOs** — from `templates/Dtos.cs.txt`: `{{Entity}}Dto` for tables/lists, `{{Entity}}DetailsDto` for get-by-id and insert/update bodies. Single-DTO variant: use the same type for `TDto` and `TDtoFull` and implement **`IDtoMapping<TEntity, TDto, TKey>` once** (one mapping class, one interface).

3. **Mapping** — from `templates/DtoMappings.cs.txt`. Use explicit interface implementations; both `IDtoMapping<…>` interfaces declare the same property names.

4. **Service** — interface from `templates/IService.cs.txt`; implementation from `templates/Service.cs.txt` (primary constructor: concrete `{{DbContext}}`, `IDtoMappingRegistry`; you may add `ILogger<T>` or other dependencies). Do **not** register the service in DI.

5. **Database** — add `DbSet<{{Entity}}>` on the context. If the project uses EF migrations, run `dotnet ef migrations add Add{{Entity}}` and update the database. A new project without migrations needs one of: migrations (package `Microsoft.EntityFrameworkCore.Design`, then the commands above), or — for prototypes only — `db.Database.EnsureCreated()` in a startup scope. Register the context with the provider and a connection string from configuration, e.g. `builder.Services.AddDbContext<{{DbContext}}>(o => o.UseSqlite(builder.Configuration.GetConnectionString("Default")));` with `"ConnectionStrings": { "Default": "Data Source=app.db" }` in `appsettings.json`.

6. **Endpoints** — detect the project's style:
   - Classes deriving `ControllerBase` / `Controller` → `templates/Controller.cs.txt` (`{{Entities}}Controller`, route `api/[controller]`).
   - `Program.cs` or endpoint modules using `MapGet` / `MapPost` / `MapGroup` → `templates/MinimalApiEndpoints.cs.txt` and call `app.Map{{Entities}}Endpoints();` after `app` is built.
   - Neither pattern → ask the user which style to use.

   Standard routes (replace `{{Entities}}` with the plural route segment, e.g. `Products`):

   | Method | Route | Service call |
   |--------|-------|----------------|
   | `POST` | `/api/{{Entities}}/query` | `GetAllAsync(PrimeTableMetaData, …)` |
   | `GET` | `/api/{{Entities}}/{id}` | `GetByIdAsync` |
   | `POST` | `/api/{{Entities}}` | `InsertAsync` |
   | `PUT` | `/api/{{Entities}}/{id}` | `UpdateAsync` |
   | `PATCH` | `/api/{{Entities}}/{id}` | `PatchUpdateAsync` (`application/json-patch+json`) |
   | `DELETE` | `/api/{{Entities}}/{id}` | `DeactivateByIdAsync` (soft delete) |

   Map `ServiceResult` to HTTP via `ServiceResultHttpExtensions` (`ToActionResult` / `ToHttpResult`).

## Example

`Product` with `Guid` key (`{{Entity}}=Product`, `{{Key}}=Guid`, `{{Namespace}}=Acme.Catalog`). Full files live in `templates/`; core types:

```csharp
using BaseCrud.Abstractions.Entities;

namespace Acme.Catalog;

public class Product : EntityBase<Guid>
{
    public string Name { get; set; } = "";

    public decimal Price { get; set; }

    public string? Description { get; set; }
}
```

```csharp
using System.Linq.Expressions;
using BaseCrud.Abstractions.Expressions;

namespace Acme.Catalog;

public sealed class ProductMappings :
    IDtoMapping<Product, ProductDto, Guid>,
    IDtoMapping<Product, ProductDetailsDto, Guid>
{
    Expression<Func<Product, ProductDto>> IDtoMapping<Product, ProductDto, Guid>.SelectExpression =>
        entity => new ProductDto
        {
            Id = entity.Id,
            Name = entity.Name,
            Price = entity.Price
        };

    Expression<Func<ProductDto, Product>> IDtoMapping<Product, ProductDto, Guid>.InsertMappingToEntity =>
        dto => new Product
        {
            Name = dto.Name,
            Price = dto.Price
        };

    Expression<Func<Product, ProductDto, Product>> IDtoMapping<Product, ProductDto, Guid>.UpdateMappingToEntity =>
        (entity, dto) => new Product
        {
            Id = entity.Id,
            Active = entity.Active,
            CreatedBy = entity.CreatedBy,
            CreatedDate = entity.CreatedDate,
            LastModifiedBy = entity.LastModifiedBy,
            LastModifiedDate = entity.LastModifiedDate,
            Name = dto.Name,
            Price = dto.Price,
            Description = entity.Description
        };

    Expression<Func<Product, ProductDetailsDto>> IDtoMapping<Product, ProductDetailsDto, Guid>.SelectExpression =>
        entity => new ProductDetailsDto
        {
            Id = entity.Id,
            Name = entity.Name,
            Price = entity.Price,
            Description = entity.Description
        };

    Expression<Func<ProductDetailsDto, Product>> IDtoMapping<Product, ProductDetailsDto, Guid>.InsertMappingToEntity =>
        dto => new Product
        {
            Name = dto.Name,
            Price = dto.Price,
            Description = dto.Description
        };

    Expression<Func<Product, ProductDetailsDto, Product>> IDtoMapping<Product, ProductDetailsDto, Guid>.UpdateMappingToEntity =>
        (entity, dto) => new Product
        {
            Id = entity.Id,
            Active = entity.Active,
            CreatedBy = entity.CreatedBy,
            CreatedDate = entity.CreatedDate,
            LastModifiedBy = entity.LastModifiedBy,
            LastModifiedDate = entity.LastModifiedDate,
            Name = dto.Name,
            Price = dto.Price,
            Description = dto.Description
        };
}
```

Also copy `ProductDto`, `ProductDetailsDto`, `IProductService`, `ProductService`, and `Products` endpoints from the templates with the same placeholders (`{{Entities}}=Products`, `{{UserKey}}` and `{{DbContext}}` from the host project).

## Pitfalls

- `SelectExpression` uses non-translatable methods → EF "could not be translated" at runtime.
- `UpdateMappingToEntity` omits `Id`, `Active`, audit fields, or DTO-unowned columns → silent data loss on update.
- Manual `services.AddScoped<IProductService, ProductService>()` → duplicates `AddBaseCrudService` registration.
- Missing `DbSet<Product>` → failures when the service queries the entity.
- Controller `PATCH` without `AddNewtonsoftJson()` → model binding fails for `JsonPatchDocument`.
- Wrong id on insert/update: `CheckInsertValidity` rejects insert when `Guid` is not `Guid.Empty` (`validation.id.empty-guid`) or `int` is not `0` (`validation.id.not-zero`); other key types must be `default` (`validation.id.invalid-id-should-be-default`). **`UpdateAsync`** with `int` id `0` returns `validation.id.is-zero`. The stock template `InsertMappingToEntity` expressions do **not** copy `Id` from the DTO, so the insert errors only occur when a custom mapping sets `Id`.

## Verify

1. `dotnet build`
2. Start the app (mapping validation runs at startup).
3. Call endpoints with a **valid auth token** (or test auth handler); unauthenticated calls get **401** because of `[Authorize]` / `.RequireAuthorization()`.
4. `POST /api/{{Entities}}` with a valid `{{Entity}}DetailsDto` body, then `POST /api/{{Entities}}/query` with `{ "first": 0, "rows": 10 }` — expect `200` and the new row in `items`.