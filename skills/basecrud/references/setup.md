# Set up BaseCrud in a .NET project

## When to use

- First time adding BaseCrud to a project (API or web app with EF Core).
- CRUD services do not resolve from DI, or startup fails with mapping-related exceptions.

## Steps

1. **Packages:** `dotnet add package BaseCrud.ALL`, or add `BaseCrud.EntityFrameworkCore` and `BaseCrud.PrimeNg` individually (both pull in `BaseCrud` and `BaseCrud.Abstractions`). Package major version matches the .NET major (10.x packages target `net10.0` with EF Core 10).

2. **`DbContext`:** define a `DbSet<TEntity>` for each CRUD entity and register the context with `AddDbContext<T>()` as usual. Service templates take the concrete `DbContext` type as `{{DbContext}}`.

3. **`IUserProfile`:** copy `templates/UserProfile.cs.txt` (`CurrentUser : IUserProfile<{{UserKey}}>`, `CurrentUser.From(ClaimsPrincipal)`). Set `{{UserKey}}` to the same type as `TUserKey` on your services (use `int` if unsure). `From` may return `null` for anonymous callers; BaseCrud accepts a null profile.

4. **Register BaseCrud** (scan every assembly that contains CRUD service implementations, `IDtoMapping` classes, `IFilterExpression` classes, or `IGlobalFilterExpression` classes). `IGlobalFilterExpression` must live in the **entity's** assembly:

   ```csharp
   using System.Reflection;
   using BaseCrud;
   using BaseCrud.Abstractions;

   builder.Services.AddBaseCrudService(new BaseCrudServiceOptions
   {
       Assemblies = [Assembly.GetExecutingAssembly()]
   });
   ```

5. **JSON for `PrimeTableMetaData`:** add converters so `filters` and the table body deserialize reliably. They are optional (BaseCrud can coerce raw `JsonElement` / Newtonsoft values) but recommended:

   ```csharp
   using BaseCrud.PrimeNg;

   // Controllers
   builder.Services.AddControllers()
       .AddJsonOptions(o =>
       {
           o.JsonSerializerOptions.Converters.Add(new FilterMetadataConverter());
           o.JsonSerializerOptions.Converters.Add(new PrimeTableMetaConverter());
       })
       .AddNewtonsoftJson(); // only if you expose JSON Patch endpoints

   // Minimal APIs
   builder.Services.ConfigureHttpJsonOptions(o =>
   {
       o.SerializerOptions.Converters.Add(new FilterMetadataConverter());
       o.SerializerOptions.Converters.Add(new PrimeTableMetaConverter());
   });
   ```

   `AddNewtonsoftJson` requires package `Microsoft.AspNetCore.Mvc.NewtonsoftJson`. With it, **MVC uses Newtonsoft for all controller JSON bodies**, so the System.Text.Json converters in `AddJsonOptions` do **not** apply to controller actions — BaseCrud still deserializes `PrimeTableMetaData` correctly under Newtonsoft (see `GetAllFilterValueTests` deserializer `"newtonsoft"`). **Minimal APIs** use `ConfigureHttpJsonOptions` (STJ); register the converters there.

   Controller projects that use `templates/Controller.cs.txt` (JSON Patch `PATCH`) should call `.AddNewtonsoftJson()` on `AddControllers()`.

6. **Authorization:** endpoint templates use `[Authorize]` and `.RequireAuthorization()`. Configure `AddAuthentication(...)` with the project's scheme, `AddAuthorization()`, and `app.UseAuthentication(); app.UseAuthorization();` — otherwise protected endpoints return 401 or fail at runtime. If the project has no auth yet, ask the user; do not remove the attributes silently. `CurrentUser.From` reads `ClaimTypes.NameIdentifier`; adjust to match the issuer's claims.

7. **HTTP mapping helper:** copy `templates/ServiceResultHttpExtensions.cs.txt` once per project (namespace of your choice).

## Example

Minimal backend bootstrap after packages and `DbContext` exist:

```csharp
using System.Reflection;
using BaseCrud;
using BaseCrud.Abstractions;
using BaseCrud.PrimeNg;

builder.Services.AddDbContext<AppDbContext>(/* provider-specific options */);

builder.Services.AddBaseCrudService(new BaseCrudServiceOptions
{
    Assemblies = [Assembly.GetExecutingAssembly()]
});

builder.Services.AddControllers()
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.Converters.Add(new FilterMetadataConverter());
        o.JsonSerializerOptions.Converters.Add(new PrimeTableMetaConverter());
    })
    .AddNewtonsoftJson(); // required for Controller PATCH + JsonPatchDocument; package Microsoft.AspNetCore.Mvc.NewtonsoftJson

builder.Services.AddAuthentication(/* scheme */)
    .AddJwtBearer(/* ... */); // package Microsoft.AspNetCore.Authentication.JwtBearer when using JWT
builder.Services.AddAuthorization();

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.Run();
```

Wire `CurrentUser.From(User)` (controllers) or `CurrentUser.From(ClaimsPrincipal)` (Minimal APIs) into service calls as in `templates/Controller.cs.txt` / `templates/MinimalApiEndpoints.cs.txt`.

## Pitfalls

- Registering `I{Entity}Service` / `{Entity}Service` manually → duplicate registrations and confusing lifetimes.
- Omitting an assembly from `Assemblies` → `MissingDtoMappingException` at startup or service type not found in DI.
- `IUserProfile<TUserKey>` key type does not match service `TUserKey` → compile error on `GetAllAsync` / other calls.
- Calling `AddBaseCrudService` twice with the **same assembly** that defines `IFilterExpression<T>` types →
  `CustomFilterExpressionsHandler` registers filters with `Dictionary.Add` and **throws** on the second scan (duplicate entity key).
  You also get duplicate scoped CRUD registrations and a second `IDtoMappingRegistry` singleton attempt — call it once.

## Verify

- Application starts without `MissingDtoMappingException` / `DuplicateDtoMappingException`.
- From a scope, `GetRequiredService<I{Entity}Service>()` resolves after you add at least one CRUD feature (`references/add-crud-feature.md`).