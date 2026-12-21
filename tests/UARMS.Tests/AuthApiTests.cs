using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UARMS.Contracts;
using UARMS.Infrastructure.Persistence;
using Xunit;

namespace UARMS.Tests;

public class AuthApiTests
{
    [Fact]
    public async Task AdminCanCreateAccountsButViewerCannot()
    {
        var path = Path.Combine(Path.GetTempPath(), $"uarms-test-{Guid.NewGuid():N}.db");
        var testPassword = $"Test!Aa1{Guid.NewGuid():N}";
        try
        {
            using var root = new WebApplicationFactory<Program>();
            using var factory = root.WithWebHostBuilder(config =>
            {
                config.UseEnvironment("Testing");
                config.UseSetting("Database:Provider", "Sqlite");
                config.UseSetting("ConnectionStrings:Uarms", $"Data Source={path};Pooling=False");
            });
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false
            });
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.Equal(Path.GetFullPath(path), Path.GetFullPath(db.Database.GetDbConnection().DataSource));
                var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
                var admin = new AppUser { UserName = "test-admin", DisplayName = "Test admin" };
                Assert.True((await users.CreateAsync(admin, testPassword)).Succeeded);
                Assert.True((await users.AddToRoleAsync(admin, RoleNames.Administrator)).Succeeded);
            }

            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/health")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("http://localhost/api/health")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/users")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login",
                new LoginRequest("test-admin", "incorrect"))).StatusCode);

            var adminToken = await LoginAsync(client, "test-admin", testPassword);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var me = await client.GetFromJsonAsync<UserProfile>("/api/auth/me");
            Assert.NotNull(me);
            Assert.Contains(RoleNames.Administrator, me!.Roles);

            var request = new CreateUserRequest("test-viewer", "Test viewer", testPassword, RoleNames.Viewer);
            using var created = await client.PostAsJsonAsync("/api/admin/users", request);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/admin/users", request)).StatusCode);

            client.DefaultRequestHeaders.Authorization = null;
            var viewerToken = await LoginAsync(client, request.UserName, testPassword);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", viewerToken);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/users")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/admin/users",
                request with { UserName = "test-other" })).StatusCode);

            await using var auditScope = factory.Services.CreateAsyncScope();
            var auditDb = auditScope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(1, await auditDb.AuditEvents.CountAsync(x => x.Action == "CreateUser"));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static async Task<string> LoginAsync(HttpClient client, string name, string password)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(name, password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<AccessTokenPayload>();
        Assert.NotNull(payload);
        Assert.False(string.IsNullOrWhiteSpace(payload!.AccessToken));
        return payload.AccessToken;
    }
}
