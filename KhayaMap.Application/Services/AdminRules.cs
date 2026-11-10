using KhayaMap.Application.Exceptions;
using KhayaMap.Domain.Enums;
using KhayaMap.Shared.Contracts.Requests;

namespace KhayaMap.Application.Services;

public static class AdminRules
{
    public static ListingStatus Listing(ListingStatus current, ListingAdminDecision decision) => (current, decision) switch
    {
        (ListingStatus.PendingApproval, ListingAdminDecision.Approve) => ListingStatus.Published,
        (ListingStatus.PendingApproval, ListingAdminDecision.Reject) => ListingStatus.Rejected,
        (ListingStatus.Published or ListingStatus.PendingApproval, ListingAdminDecision.Suspend) => ListingStatus.Suspended,
        (ListingStatus.PendingApproval or ListingStatus.Rejected or ListingStatus.Suspended or ListingStatus.Published, ListingAdminDecision.ReturnToDraft) => ListingStatus.Draft,
        _ => throw CommunityRules.Conflict("That listing action is unavailable for the current status.")
    };
    public static VerificationStatus Verification(VerificationStatus current, VerifyLandlordRequest request) => (current, request.Decision) switch
    {
        (VerificationStatus.Pending, VerificationAdminDecision.Approve) when request.IndependentlyChecked => VerificationStatus.Verified,
        (VerificationStatus.Pending, VerificationAdminDecision.Reject) => VerificationStatus.Rejected,
        (VerificationStatus.Verified, VerificationAdminDecision.Revoke) => VerificationStatus.Unverified,
        _ => throw CommunityRules.Conflict("Check the current status and confirm independent checks before approving verification.")
    };
    public static ReportStatus Report(ReportStatus current, ReportAdminDecision decision) => (current, decision) switch
    {
        (ReportStatus.Pending, ReportAdminDecision.Investigate) => ReportStatus.Investigating,
        (ReportStatus.Pending or ReportStatus.Investigating, ReportAdminDecision.Resolve) => ReportStatus.Resolved,
        (ReportStatus.Pending or ReportStatus.Investigating, ReportAdminDecision.Dismiss) => ReportStatus.Dismissed,
        _ => throw CommunityRules.Conflict("This report is already closed or that action is unavailable.")
    };
    public static string Reason(AdminDecisionRequest request)
    {
        CommunityRules.Validate(request);
        var reason = request.Reason.Trim();
        if (reason.Length < 20) throw new OperationException(400, "Provide at least 20 characters explaining the decision.");
        return reason;
    }
}
