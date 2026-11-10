using KhayaMap.Application.Exceptions;
using KhayaMap.Application.Services;
using KhayaMap.Domain.Enums;
using KhayaMap.Shared.Contracts.Requests;
using Xunit;

namespace KhayaMap.Tests.Unit;

public sealed class AdminRulesTests
{
    [Theory]
    [InlineData(ListingStatus.PendingApproval, ListingAdminDecision.Approve, ListingStatus.Published)]
    [InlineData(ListingStatus.PendingApproval, ListingAdminDecision.Reject, ListingStatus.Rejected)]
    [InlineData(ListingStatus.Published, ListingAdminDecision.Suspend, ListingStatus.Suspended)]
    [InlineData(ListingStatus.Suspended, ListingAdminDecision.ReturnToDraft, ListingStatus.Draft)]
    public void Listing_decisions_are_explicit(ListingStatus before, ListingAdminDecision decision, ListingStatus after)
        => Assert.Equal(after, AdminRules.Listing(before, decision));
    [Theory]
    [InlineData(ListingStatus.Draft)]
    [InlineData(ListingStatus.Rejected)]
    [InlineData(ListingStatus.Suspended)]
    [InlineData(ListingStatus.Published)]
    public void Only_pending_listings_can_be_approved(ListingStatus before)
        => Assert.Throws<OperationException>(() => AdminRules.Listing(before, ListingAdminDecision.Approve));
    [Fact]
    public void Verification_approval_requires_explicit_independent_checks_and_a_pending_request()
    {
        Assert.Throws<OperationException>(() => AdminRules.Verification(VerificationStatus.Pending, new() { Decision = VerificationAdminDecision.Approve }));
        Assert.Equal(VerificationStatus.Verified, AdminRules.Verification(VerificationStatus.Pending, new() { Decision = VerificationAdminDecision.Approve, IndependentlyChecked = true }));
        Assert.Equal(VerificationStatus.Unverified, AdminRules.Verification(VerificationStatus.Verified, new() { Decision = VerificationAdminDecision.Revoke }));
    }
    [Theory]
    [InlineData(ReportStatus.Pending, ReportAdminDecision.Investigate, ReportStatus.Investigating)]
    [InlineData(ReportStatus.Investigating, ReportAdminDecision.Resolve, ReportStatus.Resolved)]
    [InlineData(ReportStatus.Pending, ReportAdminDecision.Dismiss, ReportStatus.Dismissed)]
    public void Report_decisions_preserve_closed_states(ReportStatus before, ReportAdminDecision decision, ReportStatus after)
    {
        Assert.Equal(after, AdminRules.Report(before, decision));
        Assert.Throws<OperationException>(() => AdminRules.Report(ReportStatus.Resolved, decision));
    }
    [Fact]
    public void Reasons_are_required_after_trimming_and_undefined_decisions_are_invalid()
    {
        Assert.Throws<OperationException>(() => AdminRules.Reason(new ModerateListingRequest { Version = "version", Reason = "                short                ", Decision = ListingAdminDecision.Approve }));
        Assert.Throws<OperationException>(() => AdminRules.Reason(new ModerateListingRequest { Version = "version", Reason = "A sufficiently detailed reason.", Decision = (ListingAdminDecision)99 }));
    }
}
