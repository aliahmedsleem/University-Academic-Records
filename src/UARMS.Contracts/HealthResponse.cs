namespace UARMS.Contracts;

public sealed record HealthResponse(string Status, string Application, string Version, DateTimeOffset UtcTime);
