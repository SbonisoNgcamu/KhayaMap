using KhayaMap.Shared.Contracts.Responses;

namespace Accomodations.ViewModels;

public sealed record DiagnosticsViewModel(HealthResponse? Health, string? Error);
