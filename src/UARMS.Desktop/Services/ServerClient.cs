using System.Net.Http;
using System.Net.Http.Json;
using UARMS.Contracts;

namespace UARMS.Desktop.Services;

internal static class ServerClient
{
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(8)
    };

    public static bool TryParseAddress(string? input, out Uri? address)
    {
        address = null;
        if (!Uri.TryCreate(input?.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            string.IsNullOrWhiteSpace(uri.Host) ||
            uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
            uri.AbsolutePath != "/")
            return false;
        address = uri;
        return true;
    }

    public static Task<HealthResponse?> CheckAsync(Uri address) =>
        Http.GetFromJsonAsync<HealthResponse>(new Uri(address, "/api/health"));
}
