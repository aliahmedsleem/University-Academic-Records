using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;
using UARMS.Contracts;
using UARMS.Infrastructure.Persistence;
using UARMS.Server.Security;
using UARMS.Server.Academics;

var initializeAdmin = args.Contains("--initialize-admin", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(x => x != "--initialize-admin").ToArray());

// This milestone intentionally blocks production hosting until migration, key and
// deployment policies have been verified. Development supports both DB providers.
var testing = builder.Environment.IsEnvironment("Testing");
if (!builder.Environment.IsDevelopment() && !testing)
    throw new InvalidOperationException("This foundation supports Development only.");

var provider = builder.Configuration["Database:Provider"] ?? "Sqlite";
var connection = builder.Configuration.GetConnectionString("Uarms");
if (testing && (string.IsNullOrWhiteSpace(connection) || !provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase)))
    throw new InvalidOperationException("Tests require a dedicated SQLite connection.");
if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase))
{
    if (string.IsNullOrWhiteSpace(connection))
    {
        var data = Path.Combine(builder.Environment.ContentRootPath, "App_Data");
        Directory.CreateDirectory(data);
        connection = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(data, "uarms-dev.db")
        }.ToString();
    }
    builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite(connection));
}
else if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
{
    if (string.IsNullOrWhiteSpace(connection))
        throw new InvalidOperationException("Set ConnectionStrings__Uarms for the SQL Server provider.");
    builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connection));
}
else
{
    throw new InvalidOperationException("Unknown database provider.");
}

builder.Services.AddIdentityCore<AppUser>(options =>
{
    options.Password.RequiredLength = 12;
    options.Password.RequireDigit = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
})
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddSignInManager();

builder.Services.AddAuthentication(IdentityConstants.BearerScheme)
    .AddBearerToken(IdentityConstants.BearerScheme, options =>
    {
        options.BearerTokenExpiration = TimeSpan.FromMinutes(20);
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("ManageUsers", policy => policy.RequireRole(RoleNames.Administrator));
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("Login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 15,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
});

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    await DatabaseSetup.InitializeDevelopmentAsync(scope.ServiceProvider);
    if (initializeAdmin)
    {
        await DatabaseSetup.CreateFirstAdminAsync(scope.ServiceProvider);
        return;
    }
}

// Reject cleartext rather than redirecting a credential-bearing API request.
app.Use(async (context, next) =>
{
    if (!context.Request.IsHttps)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }
    context.Response.Headers.CacheControl = "no-store";
    await next();
});
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", () => Results.Ok(new HealthResponse(
    "ok", "UARMS", typeof(HealthResponse).Assembly.GetName().Version?.ToString() ?? "0.2",
    DateTimeOffset.UtcNow)));
app.MapAuthEndpoints();
app.MapAcademicEndpoints();
app.Run();

public partial class Program { }
