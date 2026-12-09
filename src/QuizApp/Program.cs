using System.Text;

using FluentValidation;
using FluentValidation.AspNetCore;

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

using QuizApp.Data;
using QuizApp.Middleware;
using QuizApp.Models;
using QuizApp.Services;

var builder = WebApplication.CreateBuilder(args);

// Add Entity Framework Core with SQL Server
// EnableRetryOnFailure handles transient errors, e.g. while an Azure SQL serverless
// database is resuming from auto-pause.
builder.Services.AddDbContext<QuizAppDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        sqlOptions => sqlOptions.EnableRetryOnFailure(
            maxRetryCount: 6,
            maxRetryDelay: TimeSpan.FromSeconds(10),
            errorNumbersToAdd: null)));

// Add ASP.NET Core Identity
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.Password.RequiredLength = 8;
    options.Password.RequireDigit = false;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireLowercase = false;
    options.User.RequireUniqueEmail = true;
})
.AddEntityFrameworkStores<QuizAppDbContext>()
.AddDefaultTokenProviders();

// Add JWT Bearer Authentication
var jwtSettings = builder.Configuration.GetSection("Jwt");
string jwtKey = jwtSettings["Key"] ?? "DefaultDevKeyThatShouldBeChangedInProduction123!";

// Outside Development the signing key must come from configuration (e.g. the Jwt__Key
// environment variable / secret), never from the development defaults in source control.
if (!builder.Environment.IsDevelopment() && jwtKey.Contains("ShouldBeChangedInProduction"))
{
    throw new InvalidOperationException(
        "Jwt:Key is not configured. Set the Jwt__Key environment variable to a strong secret.");
}

byte[] key = Encoding.UTF8.GetBytes(jwtKey);

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtSettings["Issuer"] ?? "QuizApp",
        ValidAudience = jwtSettings["Audience"] ?? "QuizApp",
        IssuerSigningKey = new SymmetricSecurityKey(key)
    };
});

builder.Services.AddAuthorization();

// Add FluentValidation
builder.Services.AddFluentValidationAutoValidation();
builder.Services.AddValidatorsFromAssemblyContaining<Program>();

// Add Application Services
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IQuizService, QuizService>();
builder.Services.AddScoped<IQuizSessionService, QuizSessionService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();

// Add CORS (allow Angular frontend)
// Cors:FrontendUrl accepts a comma-separated list, e.g. "https://app.example.com,http://localhost:4200"
string[] allowedOrigins = (builder.Configuration.GetValue<string>("Cors:FrontendUrl") ?? "http://localhost:4200")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAngularFrontend", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

// Add Controllers
builder.Services.AddControllers();

// Liveness health check used by the container platform. It intentionally does not touch
// the database, so probes don't keep a serverless (auto-pausing) database awake.
builder.Services.AddHealthChecks();

// Add Swagger/OpenAPI
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "Quiz App API",
        Version = "v1",
        Description = "A quiz application API for practicing programming knowledge"
    });

    // Add JWT authentication to Swagger
    options.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
    {
        Description = "JWT Authorization header using the Bearer scheme. Enter 'Bearer' [space] and then your token.",
        Name = "Authorization",
        In = Microsoft.OpenApi.Models.ParameterLocation.Header,
        Type = Microsoft.OpenApi.Models.SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    options.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
    {
        {
            new Microsoft.OpenApi.Models.OpenApiSecurityScheme
            {
                Reference = new Microsoft.OpenApi.Models.OpenApiReference
                {
                    Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

// Optional startup tasks, enabled per environment through configuration:
//   Database__MigrateOnStartup=true  -> applies pending EF Core migrations
//   Database__SeedSampleData=true    -> inserts sample quizzes when the database is empty
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup")
    || app.Configuration.GetValue<bool>("Database:SeedSampleData"))
{
    using IServiceScope scope = app.Services.CreateScope();
    QuizAppDbContext db = scope.ServiceProvider.GetRequiredService<QuizAppDbContext>();

    if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
    {
        await db.Database.MigrateAsync();
    }

    if (app.Configuration.GetValue<bool>("Database:SeedSampleData"))
    {
        await SampleDataSeeder.SeedAsync(db);
    }
}

// Configure the HTTP request pipeline.
// Swagger is always on in Development and can be enabled elsewhere with Swagger__Enabled=true.
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseCors("AllowAngularFrontend");
app.UseMiddleware<ExceptionHandlerMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health");

await app.RunAsync();

// Make Program class accessible for integration tests
public partial class Program { }
