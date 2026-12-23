# Set up BaseCrud in a .NET project

## When to use

- First time adding BaseCrud to a project (API or web app with EF Core).
- CRUD services do not resolve from DI, or startup fails with mapping-related exceptions.

## Steps

1. **Packages:** `dotnet add package BaseCrud.ALL`, or add `BaseCrud.EntityFrameworkCore` and `BaseCrud.PrimeNg` individually (both pull in `BaseCrud` and `BaseCrud.Abstractions`). Package major version matches the .NET major (10.x packages target `net10.0` with EF Core 10).

2. **`DbContext`:** define a `DbSet<TEntity>` for each CRUD entity and register the context with `AddDbContext<T>()` as usual. Service templates take the concrete `DbContext` type as `{{DbContext}}`.

3. **`IUserProfile`:** copy `templates/UserProfile.cs.txt` (`CurrentUser : IUserProfile<{{UserKey}}>`, `CurrentUser.From(ClaimsPrincipal)`). Set `{{UserKey}}` to the same type as `TUserKey` on your services (use `int` if unsure). `From` may return `null` for anonymous callers; BaseCrud accepts a null profile. The template maps **`UserName`** from **`ClaimTypes.Name`**, **`Id`** from **`ClaimTypes.NameIdentifier`**, and **`Fullname`** from claim `"name"`. For row ownership / tenant keys, prefer a **stable unique id** (`IUserProfile.Id` from `NameIdentifier`) over display names — usernames can change. Align `From` with your issuer’s claims if you scope data per user.

4. **Register BaseCrud** (scan every assembly that contains CRUD service implementations, `IDtoMapping` classes, or `IFilterExpression` classes). `IGlobalFilterExpression` classes are not found by this scan; they are looked up in the **entity's** assembly, so put them there:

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

   // Controllers (the controller template has a JSON Patch action, so Newtonsoft is required)
   builder.Services.AddControllers()
       .AddNewtonsoftJson();

   // Minimal APIs
   builder.Services.ConfigureHttpJsonOptions(o =>
   {
       o.SerializerOptions.Converters.Add(new FilterMetadataConverter());
       o.SerializerOptions.Converters.Add(new PrimeTableMetaConverter());
   });
   ```

   `AddNewtonsoftJson` requires package `Microsoft.AspNetCore.Mvc.NewtonsoftJson`. With it, MVC uses Newtonsoft for all controller JSON bodies, and BaseCrud reads `PrimeTableMetaData` correctly under Newtonsoft — no converters needed. Controller projects without Newtonsoft (no PATCH action) can instead register the two converters with `.AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(...))`. **Minimal APIs** use `ConfigureHttpJsonOptions` (System.Text.Json); register the converters there. The Minimal API PATCH template needs no extra package: `Microsoft.AspNetCore.JsonPatch` and `Newtonsoft.Json` come with `BaseCrud.EntityFrameworkCore`.

6. **Authorization:** endpoint templates use `[Authorize]` and `.RequireAuthorization()`. Configure `AddAuthentication(...)` with the project's scheme, `AddAuthorization()`, and `app.UseAuthentication(); app.UseAuthorization();` — otherwise protected endpoints return 401 or fail at runtime. If the project has no auth yet, ask the user; do not remove the attributes silently. If you cannot ask, default to JWT bearer: add package `Microsoft.AspNetCore.Authentication.JwtBearer`, call `builder.Services.AddAuthentication().AddJwtBearer();` (settings come from the `Authentication:Schemes:Bearer` config section), and tell the user to create a development token with `dotnet user-jwts create` — until then every endpoint returns 401.

7. **HTTP mapping helper:** copy `templates/ServiceResultHttpExtensions.cs.txt` once per project (namespace of your choice).

## Example

Minimal backend bootstrap after packages and `DbContext` exist:

```csharp
using System.Reflection;
using BaseCrud;
using BaseCrud.Abstractions;

builder.Services.AddDbContext<AppDbContext>(/* provider-specific options */);

builder.Services.AddBaseCrudService(new BaseCrudServiceOptions
{
    Assemblies = [Assembly.GetExecutingAssembly()]
});

builder.Services.AddControllers()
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
- Calling `AddBaseCrudService` twice on the same `IServiceCollection` → duplicate CRUD service registrations; call it once per app.
  Several hosts in one process (e.g. multiple `WebApplicationFactory` instances in integration tests) are fine since 10.2.0:
  custom filters are registered process-wide and an already-scanned assembly is skipped.
- Two `IFilterExpression<T>` classes for the same entity → `InvalidOperationException` at startup; keep one per entity.

## Verify

- Application starts without `MissingDtoMappingException` / `DuplicateDtoMappingException`.
- From a scope, `GetRequiredService<I{Entity}Service>()` resolves after you add at least one CRUD feature (`references/add-crud-feature.md`).