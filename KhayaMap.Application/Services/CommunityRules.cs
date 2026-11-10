using System.ComponentModel.DataAnnotations;
using KhayaMap.Application.Exceptions;
using KhayaMap.Domain.Enums;
using KhayaMap.Shared.Contracts.Requests;

namespace KhayaMap.Application.Services;

public static class CommunityRules
{
    public static void Validate(object request)
    {
        var errors = new List<ValidationResult>();
        if (!Validator.TryValidateObject(request, new ValidationContext(request), errors, true))
            throw Invalid(string.Join(" ", errors.Select(x => x.ErrorMessage)));
    }

    public static string Text(string? value, int maximum)
    {
        var text = value?.Trim() ?? "";
        if (text.Length < 10 || text.Length > maximum)
            throw Invalid($"Use between 10 and {maximum} characters, excluding surrounding spaces.");
        return text;
    }

    public static ContentStatus Moderate(ContentStatus current, CommunityModerationDecision decision)
        => (current, decision) switch
        {
            (ContentStatus.Pending or ContentStatus.Hidden, CommunityModerationDecision.Approve) => ContentStatus.Approved,
            (ContentStatus.Pending, CommunityModerationDecision.Reject) => ContentStatus.Rejected,
            (ContentStatus.Approved, CommunityModerationDecision.Hide) => ContentStatus.Hidden,
            _ => throw Conflict("That moderation action is unavailable for the current status.")
        };

    public static OperationException Invalid(string message) => new(400, message);
    public static OperationException Conflict(string message) => new(409, message);
    public static OperationException Missing() => new(404, "This community resource is unavailable.");
}
