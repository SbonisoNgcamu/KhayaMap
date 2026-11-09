using KhayaMap.Domain.Enums;

namespace KhayaMap.Domain.Entities;

public sealed class Review : MutableEntity
{
    public long ViewingRequestId { get; set; }
    public int Rating { get; set; }
    public string Comment { get; set; } = string.Empty;
    public ContentStatus Status { get; set; } = ContentStatus.Pending;
}

public sealed class ReviewResponse : MutableEntity
{
    public long ReviewId { get; set; }
    public string LandlordUserId { get; set; } = string.Empty;
    public string ResponseText { get; set; } = string.Empty;
    public ContentStatus Status { get; set; } = ContentStatus.Pending;
}

public sealed class PropertyQuestion : MutableEntity
{
    public long PropertyId { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string QuestionText { get; set; } = string.Empty;
    public ContentStatus Status { get; set; } = ContentStatus.Pending;
}

public sealed class PropertyAnswer : MutableEntity
{
    public long QuestionId { get; set; }
    public string LandlordUserId { get; set; } = string.Empty;
    public string AnswerText { get; set; } = string.Empty;
    public ContentStatus Status { get; set; } = ContentStatus.Pending;
}
