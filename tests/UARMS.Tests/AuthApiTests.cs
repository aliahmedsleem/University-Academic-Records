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

            using var branchResponse = await client.PostAsJsonAsync("/api/academic/branches",new CreateBranchRequest("فرع تجريبي"));
            Assert.Equal(HttpStatusCode.Created, branchResponse.StatusCode);
            var branch = (await branchResponse.Content.ReadFromJsonAsync<BranchSummary>())!;
            using var otherResponse = await client.PostAsJsonAsync("/api/academic/branches",new CreateBranchRequest("فرع آخر"));
            var other = (await otherResponse.Content.ReadFromJsonAsync<BranchSummary>())!;
            using var otherDeptResponse = await client.PostAsJsonAsync($"/api/academic/branches/{other.Id}/departments", new CreateDepartmentRequest("قسم الفرع الآخر"));
            Assert.Equal(HttpStatusCode.Created, otherDeptResponse.StatusCode);
            var otherDept = (await otherDeptResponse.Content.ReadFromJsonAsync<DepartmentSummary>())!;
            var request = new CreateUserRequest("test-viewer", "Test viewer", testPassword, RoleNames.Viewer, branch.Id);
            using var created = await client.PostAsJsonAsync("/api/admin/users", request);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/admin/users", request)).StatusCode);

            using var registrarResponse = await client.PostAsJsonAsync("/api/admin/users",
                new CreateUserRequest("test-registrar","Test registrar",testPassword,RoleNames.Registrar,branch.Id));
            Assert.Equal(HttpStatusCode.Created, registrarResponse.StatusCode);
            client.DefaultRequestHeaders.Authorization = null;
            var registrarToken = await LoginAsync(client,"test-registrar",testPassword);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",registrarToken);
            Assert.Equal(HttpStatusCode.Forbidden,(await client.PostAsJsonAsync("/api/academic/branches",new CreateBranchRequest("فرع غير مسموح"))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,(await client.PostAsJsonAsync($"/api/academic/branches/{other.Id}/departments",new CreateDepartmentRequest("قسم غير مسموح"))).StatusCode);
            using var deptResponse = await client.PostAsJsonAsync($"/api/academic/branches/{branch.Id}/departments",new CreateDepartmentRequest("علوم الحاسوب"));
            Assert.Equal(HttpStatusCode.Created,deptResponse.StatusCode);
            var dept = (await deptResponse.Content.ReadFromJsonAsync<DepartmentSummary>())!;
            Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsJsonAsync($"/api/academic/branches/{branch.Id}/departments",new CreateDepartmentRequest("علوم الحاسوب"))).StatusCode);
            var roster = SyntheticWorkbook.Create(("اسم الطالب","الرقم الجامعي"),("طالب تجريبي أول","T-1"),("طالب تجريبي ثان",""));
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/academic/departments/{otherDept.Id}/students")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/academic/departments/{otherDept.Id}/students/preview?fileName=synthetic.xlsx",new ByteArrayContent(roster))).StatusCode);
            string previewRoute = $"/api/academic/departments/{dept.Id}/students/preview?fileName=synthetic.xlsx";
            using var previewResponse = await client.PostAsync(previewRoute,new ByteArrayContent(roster));
            Assert.Equal(HttpStatusCode.OK,previewResponse.StatusCode);
            var preview = (await previewResponse.Content.ReadFromJsonAsync<RosterPreview>())!;
            Assert.Equal(2,preview.Ready);
            Assert.Empty((await client.GetFromJsonAsync<StudentSummary[]>($"/api/academic/departments/{dept.Id}/students"))!);
            string importRoute = $"/api/academic/departments/{dept.Id}/students/import?fileName=synthetic.xlsx&previewToken={preview.Token}";
            using var importResponse = await client.PostAsync(importRoute,new ByteArrayContent(roster));
            Assert.Equal(HttpStatusCode.OK,importResponse.StatusCode);
            Assert.Equal(2,(await importResponse.Content.ReadFromJsonAsync<RosterImportResult>())!.Imported);
            Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsync(importRoute,new ByteArrayContent(roster))).StatusCode);
            var overlaps = SyntheticWorkbook.Create(("اسم الطالب","الرقم الجامعي"),("طالب تجريبي ثان",""),("طالب جديد ثالث",""));
            using var overlapResponse = await client.PostAsync(previewRoute,new ByteArrayContent(overlaps));
            Assert.Equal(HttpStatusCode.OK,overlapResponse.StatusCode);
            var overlap = (await overlapResponse.Content.ReadFromJsonAsync<RosterPreview>())!;
            Assert.Equal(1,overlap.Ready);
            Assert.Equal(1,overlap.NeedsReview);
            var multi=SyntheticWorkbook.CreateSheets(
                new("قائمة أولى",[["القسم : علوم الحاسوب"],["اسم الطالب"],["طالب اضافي اول"]]),
                new("قائمة ثانية",[["القسم : قسم آخر"],["اسم الطالب"],["طالب اضافي ثان"]]),
                new("الاوائل",[["اسم الطالب"],["طالب اضافي اول"]]));
            using var multiResponse=await client.PostAsync(previewRoute,new ByteArrayContent(multi));
            Assert.Equal(HttpStatusCode.OK,multiResponse.StatusCode);
            var multiPreview=(await multiResponse.Content.ReadFromJsonAsync<RosterPreview>())!;
            Assert.True(multiPreview.RequiresTableChoice);Assert.False(multiPreview.CanImport);
            using var wrongResponse=await client.PostAsync(previewRoute+"&tableId=s2",new ByteArrayContent(multi));
            var wrong=(await wrongResponse.Content.ReadFromJsonAsync<RosterPreview>())!;
            Assert.False(wrong.CanImport);Assert.Contains("لا يطابق",wrong.BlockedReason!);
            using var wrongImport=await client.PostAsync($"/api/academic/departments/{dept.Id}/students/import?fileName=synthetic.xlsx&tableId=s2&previewToken={wrong.Token}",new ByteArrayContent(multi));
            Assert.Equal(HttpStatusCode.Conflict,wrongImport.StatusCode);
            using var correctResponse=await client.PostAsync(previewRoute+"&tableId=s1",new ByteArrayContent(multi));
            var correct=(await correctResponse.Content.ReadFromJsonAsync<RosterPreview>())!;
            Assert.True(correct.CanImport);Assert.Equal(1,correct.Ready);
            using var forgedChoice=await client.PostAsync($"/api/academic/departments/{dept.Id}/students/import?fileName=synthetic.xlsx&tableId=s2&previewToken={correct.Token}",new ByteArrayContent(multi));
            Assert.Equal(HttpStatusCode.Conflict,forgedChoice.StatusCode);
            var scoped = (await client.GetFromJsonAsync<AcademicDashboard>("/api/academic/dashboard"))!;
            Assert.Equal(1,scoped.BranchCount); Assert.Equal(1,scoped.DepartmentCount); Assert.Equal(2,scoped.StudentCount);
            Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync($"/api/academic/branches/{other.Id}/departments")).StatusCode);
            client.DefaultRequestHeaders.Authorization = null;
            var viewerToken = await LoginAsync(client, request.UserName, testPassword);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", viewerToken);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/users")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/admin/users",
                request with { UserName = "test-other" })).StatusCode);

            Assert.Equal(HttpStatusCode.Forbidden,(await client.PostAsync(previewRoute,new ByteArrayContent(roster))).StatusCode);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",adminToken);
            var total = (await client.GetFromJsonAsync<AcademicDashboard>("/api/academic/dashboard"))!;
            Assert.Equal(2,total.BranchCount); Assert.Equal(2,total.DepartmentCount); Assert.Equal(2,total.StudentCount);
            await using var auditScope = factory.Services.CreateAsyncScope();
            var auditDb = auditScope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(2, await auditDb.AuditEvents.CountAsync(x => x.Action == "CreateUser"));
            Assert.Equal(2, await auditDb.Students.CountAsync());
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
