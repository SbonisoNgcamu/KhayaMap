using KhayaMap.Application.Exceptions;
using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using KhayaMap.Shared.Contracts.Requests;

namespace KhayaMap.Application.Services;

// Pure rules: no HTTP, EF, storage, local machine timezone, or wall-clock reads.
public static class ViewingRules
{
    public static readonly TimeSpan SouthAfricaOffset = TimeSpan.FromHours(2);
    public static ViewingStatus EffectiveStatus(ViewingRequest request, DateTimeOffset now)
        => request.Status == ViewingStatus.Pending && request.PreferredEndTime <= now ? ViewingStatus.Expired : request.Status;

    public static void ValidateWindow(DateTimeOffset start, DateTimeOffset end, DateTimeOffset now)
    {
        if (start <= now || start > now.AddDays(90)) throw Invalid("Choose a future viewing within the next 90 days.");
        var duration = end - start;
        if (duration < TimeSpan.FromMinutes(15) || duration > TimeSpan.FromHours(2)) throw Invalid("Allow between 15 minutes and two hours for a viewing.");
        var localStart = start.ToOffset(SouthAfricaOffset); var localEnd = end.ToOffset(SouthAfricaOffset);
        if (localStart.Date != localEnd.Date || localStart.TimeOfDay < TimeSpan.FromHours(8) || localEnd.TimeOfDay > TimeSpan.FromHours(18))
            throw Invalid("Choose a time between 08:00 and 18:00 South African time on the same day.");
    }

    public static ViewingStatus ValidateDecision(ViewingRequest viewing, bool landlord, ViewingDecision decision, DateTimeOffset now)
    {
        if (!Enum.IsDefined(decision)) throw Invalid("Choose a supported viewing action.");
        var status = EffectiveStatus(viewing, now);
        if (!landlord)
        {
            if (decision != ViewingDecision.Cancel) throw new OperationException(403, "Tenants can only cancel their own requests.");
            if (status is not (ViewingStatus.Pending or ViewingStatus.Confirmed) ||
                status == ViewingStatus.Confirmed && viewing.ConfirmedStartTime <= now) throw Conflict("This viewing can no longer be cancelled by the tenant.");
            return ViewingStatus.Cancelled;
        }
        switch (decision)
        {
            case ViewingDecision.Confirm when status == ViewingStatus.Pending:
                ValidateWindow(viewing.PreferredStartTime, viewing.PreferredEndTime, now); return ViewingStatus.Confirmed;
            case ViewingDecision.Decline when status == ViewingStatus.Pending: return ViewingStatus.Declined;
            case ViewingDecision.Cancel when status is ViewingStatus.Pending or ViewingStatus.Confirmed: return ViewingStatus.Cancelled;
            case ViewingDecision.Complete when status == ViewingStatus.Confirmed && viewing.ConfirmedEndTime <= now: return ViewingStatus.Completed;
            default: throw Conflict("That action is not available for this viewing's current status or time.");
        }
    }
    public static OperationException Invalid(string message) => new(400, message);
    public static OperationException Conflict(string message) => new(409, message);
}
