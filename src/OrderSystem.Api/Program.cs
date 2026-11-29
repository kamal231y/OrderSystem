using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using OrderSystem.Api.Data;
using OrderSystem.Api.Domain;
using OrderSystem.Api.Middleware;
using OrderSystem.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// 1. Database: register EF Core with SQLite using the configured connection string.
var connectionString = builder.Configuration.GetConnectionString("Default") ?? "Data Source=ordersystem.db";
builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite(connectionString));

// 2. Application services & password hashing registered with scoped lifetime.
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IOrderService, OrderService>();

// 3. JWT Bearer authentication: key must be supplied via user secrets, env var, or appsettings.Development.json.
var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Jwt:Key configuration is missing. Set it via user secrets or Jwt__Key environment variable.");
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "OrderSystem";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "OrderSystem";

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

builder.Services.AddAuthorization();

// 4. Swagger / OpenAPI with JWT Bearer button for interactive testing in Development.
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "OrderSystem API", Version = "v1" });
    var jwtSecurityScheme = new OpenApiSecurityScheme
    {
        Scheme = "bearer",
        BearerFormat = "JWT",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Description = "Enter your JWT token",
        Reference = new OpenApiReference
        {
            Id = JwtBearerDefaults.AuthenticationScheme,
            Type = ReferenceType.SecurityScheme
        }
    };
    options.AddSecurityDefinition(jwtSecurityScheme.Reference.Id, jwtSecurityScheme);
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        { jwtSecurityScheme, Array.Empty<string>() }
    });
});

// 5. Controllers: serialize enums as strings and format 400 validation errors consistently.
builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .Where(m => !string.IsNullOrWhiteSpace(m));

            var detail = string.Join(" ", errors);
            return new BadRequestObjectResult(new
            {
                status = StatusCodes.Status400BadRequest,
                title = "Bad Request",
                detail = string.IsNullOrWhiteSpace(detail) ? "Validation failed." : detail,
                traceId = context.HttpContext.TraceIdentifier
            });
        };
    });

var app = builder.Build();

// 6. Create SQLite schema (if missing) and seed default Admin/Customer users on startup.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
    await db.Database.EnsureCreatedAsync();
    await DbSeeder.SeedAsync(db, hasher);
}

// 7. HTTP request pipeline: global exception handler -> Swagger (Dev) -> AuthN -> AuthZ -> Controllers.
app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
    app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
}

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

// Expose the entry point to the test project for WebApplicationFactory tests.
public partial class Program { }
