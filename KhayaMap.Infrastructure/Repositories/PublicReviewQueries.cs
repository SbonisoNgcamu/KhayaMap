using KhayaMap.Domain.Enums;
using KhayaMap.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KhayaMap.Infrastructure.Repositories;

// One publication predicate serves property reviews, listing ratings and rating filters.
internal static class PublicReviewQueries
{
    public static IQueryable<PublicViewingReview> ForPublishedUnits(KhayaMapDbContext db) =>
        from review in db.Reviews.AsNoTracking()
        join viewing in db.ViewingRequests on review.ViewingRequestId equals viewing.Id
        join unit in db.RentalUnits on viewing.RentalUnitId equals unit.Id
        where review.Status == ContentStatus.Approved && viewing.Status == ViewingStatus.Completed && unit.Status == UnitStatus.Published
        select new PublicViewingReview { Id = review.Id, PropertyId = unit.PropertyId, UnitName = unit.UnitName,
            Rating = review.Rating, Comment = review.Comment, CreatedAt = review.CreatedAt };
}

internal sealed class PublicViewingReview
{
    public long Id { get; init; }
    public long PropertyId { get; init; }
    public string UnitName { get; init; } = "";
    public int Rating { get; init; }
    public string Comment { get; init; } = "";
    public DateTimeOffset CreatedAt { get; init; }
}
