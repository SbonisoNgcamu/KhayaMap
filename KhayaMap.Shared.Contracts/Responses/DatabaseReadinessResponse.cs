namespace KhayaMap.Shared.Contracts.Responses;

public sealed record DatabaseReadinessResponse(bool IsReady, string Status, DateTimeOffset CheckedAtUtc);
