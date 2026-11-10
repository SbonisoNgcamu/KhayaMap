using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace Accomodations.ViewModels;

public sealed record AdminListViewModel<T>(CommunityPage<T> Results, AdminListRequest Filter);
public sealed record AdminDashboardViewModel(AdminDashboardResponse Counts, IReadOnlyList<AdminReportRow> Reports, IReadOnlyList<AdminAuditRow> Activity);
public sealed record AdminReferenceViewModel(CommunityPage<AdminReferenceRow> Results, AdminReferenceKind Kind, AdminListRequest Filter, AdminReferenceOptions Options);
