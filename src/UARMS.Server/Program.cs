using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;
using UARMS.Contracts;
using UARMS.Infrastructure.Persistence;
using UARMS.Server.Security;
using UARMS.Server.Academics;

var initializeAdmin = args.Contains("--initialize-admin", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(x => x != "--initialize-admin").ToArray());

// Production remains blocked. Pilot requires explicit durable data/key paths and a loopback-only HTTPS proxy.
var testing = builder.Environment.IsEnvironment("Testing");
var pilot=builder.Environment.IsEnvironment("Pilot");
if (!builder.Environment.IsDevelopment() && !testing && !pilot)
    throw new InvalidOperationException("This release supports Development, Testing or restricted Pilot only.");
if(pilot)
{
    int port=builder.Configuration.GetValue<int>("Pilot:Port",7243);
    if(port is <1024 or >65535)throw new InvalidOperationException("Invalid Pilot port.");
    if(builder.Configuration.GetSection("Kestrel:Endpoints").GetChildren().Any()||
       builder.Configuration.GetValue<bool>("ASPNETCORE_FORWARDEDHEADERS_ENABLED"))
        throw new InvalidOperationException("Pilot requires the built-in loopback-only proxy configuration.");
    builder.WebHost.ConfigureKestrel(o=>o.Listen(IPAddress.Loopback,port));
    string? keys=builder.Configuration["Pilot:KeysDirectory"];
    if(string.IsNullOrWhiteSpace(keys)||!Path.IsPathFullyQualified(keys))
        throw new InvalidOperationException("Pilot requires an absolute persistent Data Protection key directory.");
    Directory.CreateDirectory(keys);
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keys)).SetApplicationName("UARMS-Pilot");
    var hosts=builder.Configuration["AllowedHosts"];
    if(string.IsNullOrWhiteSpace(hosts)||hosts.Contains('*'))
        throw new InvalidOperationException("Pilot requires an explicit AllowedHosts allowlist.");
    builder.Services.Configure<ForwardedHeadersOptions>(o=>
    {
        o.ForwardedHeaders=ForwardedHeaders.XForwardedFor|ForwardedHeaders.XForwardedProto;
        o.ForwardLimit=1;
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
        o.KnownProxies.Add(IPAddress.Loopback);
        o.RequireHeaderSymmetry=true;
    });
}

var provider = builder.Configuration["Database:Provider"] ?? "Sqlite";
var connection = builder.Configuration.GetConnectionString("Uarms");
if(pilot)
{
    if(string.IsNullOrWhiteSpace(connection)||!provider.Equals("Sqlite",StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Pilot requires an explicit SQLite connection.");
    var dbPath=new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connection).DataSource;
    if(!Path.IsPathFullyQualified(dbPath))
        throw new InvalidOperationException("Pilot requires an absolute database file path.");
}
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

// Trust one only-local Nginx hop. Reject cleartext rather than redirecting credential-bearing requests.
if(pilot)app.UseForwardedHeaders();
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
