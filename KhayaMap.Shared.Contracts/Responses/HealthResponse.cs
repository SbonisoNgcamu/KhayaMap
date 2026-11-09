namespace KhayaMap.Shared.Contracts.Responses;

public sealed record HealthResponse(string Status, string Service, DateTimeOffset CheckedAtUtc);
