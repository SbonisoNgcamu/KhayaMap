using KhayaMap.Application.Exceptions;
using KhayaMap.Application.Services;
using KhayaMap.Domain.Enums;
using KhayaMap.Shared.Contracts.Requests;
using Xunit;

namespace KhayaMap.Tests.Unit;

public sealed class CommunityRulesTests
{
    [Theory]
    [InlineData(ContentStatus.Pending, CommunityModerationDecision.Approve, ContentStatus.Approved)]
    [InlineData(ContentStatus.Pending, CommunityModerationDecision.Reject, ContentStatus.Rejected)]
    [InlineData(ContentStatus.Approved, CommunityModerationDecision.Hide, ContentStatus.Hidden)]
    [InlineData(ContentStatus.Hidden, CommunityModerationDecision.Approve, ContentStatus.Approved)]
    public void Supported_moderation_transitions_are_explicit(ContentStatus current, CommunityModerationDecision decision, ContentStatus expected)
        => Assert.Equal(expected, CommunityRules.Moderate(current, decision));

    [Theory]
    [InlineData(ContentStatus.Approved, CommunityModerationDecision.Approve)]
    [InlineData(ContentStatus.Rejected, CommunityModerationDecision.Approve)]
    [InlineData(ContentStatus.Pending, CommunityModerationDecision.Hide)]
    [InlineData(ContentStatus.Hidden, CommunityModerationDecision.Reject)]
    public void Invalid_or_duplicate_decisions_are_conflicts(ContentStatus current, CommunityModerationDecision decision)
        => Assert.Equal(409, Assert.Throws<OperationException>(() => CommunityRules.Moderate(current, decision)).StatusCode);

    [Fact]
    public void Text_is_trimmed_and_boundaries_are_enforced_after_trimming()
    {
        Assert.Equal("Ten letters", CommunityRules.Text("  Ten letters  ", 11));
        Assert.Throws<OperationException>(() => CommunityRules.Text("       short       ", 100));
        Assert.Throws<OperationException>(() => CommunityRules.Text(new string('x', 1501), 1500));
        Assert.Throws<OperationException>(() => CommunityRules.Text(null, 100));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void Ratings_outside_one_to_five_are_rejected(int rating)
        => Assert.Throws<OperationException>(() => CommunityRules.Validate(new CreateReviewRequest { ViewingRequestId = 1, Rating = rating, Comment = "A detailed viewing review." }));

    [Fact]
    public void Missing_report_reason_and_invalid_page_or_filter_are_rejected()
    {
        Assert.Throws<OperationException>(() => CommunityRules.Validate(new CreateReportRequest { Description = "Something to investigate." }));
        Assert.Throws<OperationException>(() => CommunityRules.Validate(new CommunityPageRequest { Page = 0 }));
        Assert.Throws<OperationException>(() => CommunityRules.Validate(new CommunityModerationListRequest { Status = "anything" }));
    }
}
