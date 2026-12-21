using UARMS.Contracts;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.UseHttpsRedirection();

app.MapGet("/api/health", (HttpContext context) =>
{
    context.Response.Headers.CacheControl = "no-store";
    var version = typeof(HealthResponse).Assembly.GetName().Version?.ToString() ?? "0.1";
    return Results.Ok(new HealthResponse("ok", "UARMS", version, DateTimeOffset.UtcNow));
});

app.Run();
