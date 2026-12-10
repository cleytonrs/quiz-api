using System.Text;
using System.Threading.RateLimiting;

using FluentValidation;
using FluentValidation.AspNetCore;

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

using QuizApp.Authorization;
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

    // Temporarily lock an account after repeated failed sign-ins
    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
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
    // Keep the JWT claim names as issued ("sub", "role") instead of mapping them to the long
    // WS-Federation URIs, so role checks and user id lookups are explicit and predictable.
    options.MapInboundClaims = false;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        NameClaimType = "sub",
        RoleClaimType = "role",
        ClockSkew = TimeSpan.FromMinutes(1),
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtSettings["Issuer"] ?? "QuizApp",
        ValidAudience = jwtSettings["Audience"] ?? "QuizApp",
        IssuerSigningKey = new SymmetricSecurityKey(key)
    };
});

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AppPolicies.AdminOnly, policy => policy.RequireRole(AppRoles.Admin));
});

// Rate limiting for the authentication endpoints (per client IP): slows down credential
// stuffing and mass registrations. Rejected requests get 429 Too Many Requests.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(AppPolicies.AuthRateLimit, httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

// The API runs behind the Azure Container Apps ingress (TLS termination), so the client IP
// and scheme come from the X-Forwarded-* headers set by the platform.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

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
        // Bearer tokens are sent in the Authorization header (no cookies), so credentials
        // (AllowCredentials) are not needed.
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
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

// Admin role: created on startup; the user whose e-mail is in Admin__Email (a secret) gets it.
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup")
    || !string.IsNullOrWhiteSpace(app.Configuration["Admin:Email"]))
{
    using IServiceScope scope = app.Services.CreateScope();
    await AdminRoleSeeder.SeedAsync(scope.ServiceProvider, app.Configuration["Admin:Email"]);
}

// Configure the HTTP request pipeline.
// Swagger is always on in Development and can be enabled elsewhere with Swagger__Enabled=true.
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseForwardedHeaders();

// Basic security headers for every API response
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next();
});

app.UseHttpsRedirection();
app.UseCors("AllowAngularFrontend");
app.UseMiddleware<ExceptionHandlerMiddleware>();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health");

await app.RunAsync();

// Make Program class accessible for integration tests
public partial class Program { }
