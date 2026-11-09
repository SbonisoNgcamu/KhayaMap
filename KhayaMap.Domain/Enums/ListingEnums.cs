namespace KhayaMap.Domain.Enums;

// Values are persisted in SQL; assign explicit numbers to keep future additions compatible.
public enum ListingStatus { Draft = 0, PendingApproval = 1, Published = 2, Rejected = 3, Suspended = 4, Archived = 5 }
public enum UnitStatus { Draft = 0, Published = 1, Suspended = 2, Archived = 3 }
public enum LocationVisibility { Approximate = 0, Exact = 1 }
public enum LocationAccuracy { Approximate = 0, Exact = 1 }
public enum VerificationStatus { Unverified = 0, Pending = 1, Verified = 2, Rejected = 3 }
public enum ViewingStatus { Pending = 0, Confirmed = 1, Declined = 2, Cancelled = 3, Completed = 4, Expired = 5 }
public enum ContentStatus { Pending = 0, Approved = 1, Rejected = 2, Hidden = 3 }
public enum ReportStatus { Pending = 0, Investigating = 1, Resolved = 2, Dismissed = 3 }
public enum ReportReason
{
    FakeListing = 0, IncorrectPrice = 1, MisleadingImages = 2, SuspiciousPaymentRequest = 3,
    IncorrectLocation = 4, UnavailableAccommodation = 5, InappropriateContent = 6, Other = 7
}
public enum AmenityCategory { Connectivity = 0, Utilities = 1, Security = 2, Facilities = 3, Accessibility = 4, Lifestyle = 5 }
public enum NotificationType { General = 0, Viewing = 1, Listing = 2, Moderation = 3, Verification = 4 }
