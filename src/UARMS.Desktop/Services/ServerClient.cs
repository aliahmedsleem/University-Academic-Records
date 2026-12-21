using System.Net;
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

    private static async Task<T> SendAsync<T>(Uri address, string route, HttpMethod method,
        string? token = null, object? body = null) where T : class
    {
        using var request = new HttpRequestMessage(method, new Uri(address, route));
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
        using var response = await Http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            // Only display controlled messages, never server diagnostics or token contents.
            var message = response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "بيانات الدخول غير صحيحة أو انتهت الجلسة.",
                HttpStatusCode.Forbidden => "ليس لديك صلاحية لهذا الإجراء.",
                HttpStatusCode.TooManyRequests => "محاولات كثيرة. حاول بعد دقيقة.",
                HttpStatusCode.Conflict => "اسم المستخدم موجود أو تعذر حفظ الحساب.",
                HttpStatusCode.BadRequest => "تحقق من البيانات وسياسة كلمة المرور.",
                _ => "تعذر إتمام الطلب من الخادم."
            };
            throw new ApiException(response.StatusCode, message);
        }
        return await response.Content.ReadFromJsonAsync<T>()
            ?? throw new System.Text.Json.JsonException("Empty response.");
    }
}
