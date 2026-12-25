namespace QrManager.Domain.Enums;

// Stored as uppercase names in varchar columns with CHECK constraints (ADR-0002), e.g. PastDue -> PAST_DUE.

public enum RecordStatus { Draft, Active, Inactive, Blocked, Archived }

public enum MembershipStatus { Invited, Active, Suspended, Left }

public enum QrType { Url, Text, Email, Phone, Sms, Wifi, Vcard, Social, Payment }

public enum QrMode { Static, Dynamic }

public enum QrLifecycleStatus { Active, Paused, Archived, Blocked }

public enum SubscriptionStatus { Trialing, Active, PastDue, Cancelled, Expired, Paused }

/// <summary>Custom: an agreed price until an agreed day, for a plan that the platform team assigns.</summary>
public enum BillingCycle { Monthly, Yearly, Custom }

public enum InvoiceStatus { Draft, Issued, Paid, Void, Overdue }

public enum PaymentStatus { Pending, Authorized, Succeeded, Failed, Refunded, PartiallyRefunded }

public enum PaymentReviewReason { InvoicePaid, InvoiceVoid, AmountMismatch }

public enum JobStatus { Queued, Running, Completed, Failed, Cancelled }

public enum BulkItemStatus { Pending, Success, Failed, Skipped }

public enum DomainStatus { Pending, Verified, Revoked }
public enum WebhookDeliveryStatus { Pending, Succeeded, Failed, Cancelled }

/// <summary>Who caused an audit row. Staff is the platform team acting on a customer's organization.</summary>
public enum AuditActorType { User, ApiKey, Staff, System }

public enum SecuritySeverity { Info, Low, Medium, High, Critical }

public enum AbuseReviewStatus { Open, UnderReview, Actioned, Rejected, Closed }

public enum ExternalSignInPurpose { SignIn, Link }
