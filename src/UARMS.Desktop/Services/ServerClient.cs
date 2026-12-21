using System.Net;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using UARMS.Contracts;

namespace UARMS.Desktop.Services;

internal sealed class ApiException(HttpStatusCode statusCode, string message) : Exception(message)
{
    public HttpStatusCode StatusCode { get; } = statusCode;
}

internal static class ServerClient
{
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
    { Timeout = TimeSpan.FromSeconds(12) };

    public static bool TryParseAddress(string? input, out Uri? address)
    {
        address = null;
        if (!Uri.TryCreate(input?.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrWhiteSpace(uri.Host) ||
            uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
            uri.AbsolutePath != "/")
            return false;
        address = uri;
        return true;
    }

    public static Task<HealthResponse> CheckAsync(Uri address) =>
        SendAsync<HealthResponse>(address, "/api/health", HttpMethod.Get);

    public static Task<AccessTokenPayload> LoginAsync(Uri address, LoginRequest request) =>
        SendAsync<AccessTokenPayload>(address, "/api/auth/login", HttpMethod.Post, body: request);

    public static Task<UserProfile> MeAsync(Uri address, string token) =>
        SendAsync<UserProfile>(address, "/api/auth/me", HttpMethod.Get, token);

    public static Task<UserProfile[]> UsersAsync(Uri address, string token) =>
        SendAsync<UserProfile[]>(address, "/api/admin/users", HttpMethod.Get, token);

    public static Task<UserProfile> CreateUserAsync(Uri address, string token, CreateUserRequest body) =>
        SendAsync<UserProfile>(address, "/api/admin/users", HttpMethod.Post, token, body);

    public static Task<AcademicDashboard> DashboardAsync(Uri address, string token) =>
        SendAsync<AcademicDashboard>(address, "/api/academic/dashboard", HttpMethod.Get, token);
    public static Task<BranchSummary> CreateBranchAsync(Uri address, string token, string name) =>
        SendAsync<BranchSummary>(address, "/api/academic/branches", HttpMethod.Post, token, new CreateBranchRequest(name));
    public static Task<DepartmentSummary[]> DepartmentsAsync(Uri address, string token, Guid branch) =>
        SendAsync<DepartmentSummary[]>(address, $"/api/academic/branches/{branch}/departments", HttpMethod.Get, token);
    public static Task<DepartmentSummary> CreateDepartmentAsync(Uri address, string token, Guid branch, string name) =>
        SendAsync<DepartmentSummary>(address, $"/api/academic/branches/{branch}/departments", HttpMethod.Post, token, new CreateDepartmentRequest(name));
    public static Task<StudentSummary[]> StudentsAsync(Uri address, string token, Guid dept) =>
        SendAsync<StudentSummary[]>(address, $"/api/academic/departments/{dept}/students", HttpMethod.Get, token);
    public static Task<StudentSearchResult> SearchStudentsAsync(Uri address,string token,string query) =>
        SendAsync<StudentSearchResult>(address,"/api/academic/students/search?q="+Uri.EscapeDataString(query),HttpMethod.Get,token);
    public static Task<StudentAnnualDetail> AnnualRecordsAsync(Uri address,string token,Guid studentId) =>
        SendAsync<StudentAnnualDetail>(address,$"/api/academic/students/{studentId}/annual-records",HttpMethod.Get,token);
    public static Task<UserProfile> AssignBranchAsync(Uri address, string token, string userId, Guid branch) =>
        SendAsync<UserProfile>(address, $"/api/admin/users/{Uri.EscapeDataString(userId)}/branch", HttpMethod.Post, token, new AssignBranchRequest(branch));
    public static Task<RosterPreview> PreviewAsync(Uri address, string token, Guid dept, string path,string? tableId=null) =>
        UploadAsync<RosterPreview>(address, token, $"/api/academic/departments/{dept}/students/preview", path, null,tableId);
    public static Task<RosterImportResult> ImportAsync(Uri address, string token, Guid dept, string path, string previewToken,string? tableId) =>
        UploadAsync<RosterImportResult>(address, token, $"/api/academic/departments/{dept}/students/import", path, previewToken,tableId);

    private static readonly HttpClient UploadHttp = new(new HttpClientHandler { AllowAutoRedirect = false })
    { Timeout = TimeSpan.FromSeconds(90) };

    private static async Task<T> UploadAsync<T>(Uri address, string token, string route, string path, string? previewToken,string? tableId) where T : class
    {
        var query = "?fileName=" + Uri.EscapeDataString(Path.GetFileName(path));
        if (previewToken is not null) query += "&previewToken=" + Uri.EscapeDataString(previewToken);
        if(tableId is not null)query+="&tableId="+Uri.EscapeDataString(tableId);
        using var stream = File.OpenRead(path);
        if (stream.Length > 16 * 1024 * 1024) throw new IOException("File too large.");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(address, route + query));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = new StreamContent(stream);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var response = await UploadHttp.SendAsync(request);
        return await ReadResponseAsync<T>(response);
    }

    private static async Task<T> SendAsync<T>(Uri address, string route, HttpMethod method,
        string? token = null, object? body = null) where T : class
    {
        using var request = new HttpRequestMessage(method, new Uri(address, route));
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
        using var response = await Http.SendAsync(request);
        return await ReadResponseAsync<T>(response);
    }

    private static async Task<T> ReadResponseAsync<T>(HttpResponseMessage response) where T : class
    {
        if (!response.IsSuccessStatusCode)
        {
            // Only display controlled messages, never server diagnostics or token contents.
            var message = response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "بيانات الدخول غير صحيحة أو انتهت الجلسة.",
                HttpStatusCode.Forbidden => "ليس لديك صلاحية لهذا الإجراء.",
                HttpStatusCode.TooManyRequests => "محاولات كثيرة. حاول بعد دقيقة.",
                HttpStatusCode.Conflict => "البيانات مكررة أو تغيرت. أعد المحاولة.",
                HttpStatusCode.NotFound => "السجل غير موجود أو خارج صلاحيتك.",
                HttpStatusCode.BadRequest => "تحقق من البيانات وسياسة كلمة المرور.",
                _ => "تعذر إتمام الطلب من الخادم."
            };
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict)
            {
                try
                {
                    var error = await response.Content.ReadFromJsonAsync<ApiError>();
                    if (error?.Message is { Length: > 0 and <= 300 }) message = error.Message;
                }
                catch (Exception ex) when (ex is System.Text.Json.JsonException or NotSupportedException) { }
            }
            throw new ApiException(response.StatusCode, message);
        }
        return await response.Content.ReadFromJsonAsync<T>()
            ?? throw new System.Text.Json.JsonException("Empty response.");
    }
}
