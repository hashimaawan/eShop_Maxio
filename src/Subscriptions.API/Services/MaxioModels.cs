using System.Text.Json.Serialization;

namespace eShop.Subscriptions.API.Services;

// Wire models for the Maxio Advanced Billing REST API. These mirror only the
// fields the integration consumes. Serialization uses a snake_case naming policy
// (configured on the HttpClient), so PascalCase members map to Maxio's snake_case JSON.

// ----- Products / Plans -----

public sealed class MaxioProductEnvelope
{
    public MaxioProduct Product { get; set; } = default!;
}

public sealed class MaxioProduct
{
    public int Id { get; set; }
    public string Handle { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public long PriceInCents { get; set; }
    public int Interval { get; set; }
    public string IntervalUnit { get; set; } = string.Empty;
    public bool RequireCreditCard { get; set; }
}

// ----- Customers -----

public sealed class MaxioCustomerEnvelope
{
    public MaxioCustomer Customer { get; set; } = default!;
}

public sealed class MaxioCustomer
{
    public int Id { get; set; }
    public string? Reference { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Email { get; set; }
}

// ----- Subscriptions -----

public sealed class MaxioSubscriptionEnvelope
{
    public MaxioSubscription Subscription { get; set; } = default!;
}

public sealed class MaxioSubscription
{
    public int Id { get; set; }
    public string State { get; set; } = string.Empty;
    public string? PreviousState { get; set; }
    public long BalanceInCents { get; set; }
    public long TotalRevenueInCents { get; set; }
    public long ProductPriceInCents { get; set; }
    public long CurrentBillingAmountInCents { get; set; }
    public bool CancelAtEndOfPeriod { get; set; }
    public DateTimeOffset? CurrentPeriodStartedAt { get; set; }
    public DateTimeOffset? CurrentPeriodEndsAt { get; set; }
    public DateTimeOffset? NextAssessmentAt { get; set; }
    public DateTimeOffset? CanceledAt { get; set; }
    public DateTimeOffset? DelayedCancelAt { get; set; }
    public MaxioProduct? Product { get; set; }
    public MaxioCustomer? Customer { get; set; }
}

// ----- Usage -----

public sealed class MaxioUsageEnvelope
{
    public MaxioUsage Usage { get; set; } = default!;
}

public sealed class MaxioUsage
{
    public long Id { get; set; }
    public string? Memo { get; set; }
    public int ComponentId { get; set; }
    public int SubscriptionId { get; set; }
}

// ----- Components -----

public sealed class MaxioComponentEnvelope
{
    public MaxioComponent Component { get; set; } = default!;
}

public sealed class MaxioComponent
{
    public int Id { get; set; }
    public string Handle { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    // For family components this is "metered_component"; for the subscription-component
    // read endpoint it is "metered". The integration treats both as the metered kind.
    public string Kind { get; set; } = string.Empty;
    public int? ProductFamilyId { get; set; }
    // Present on the subscription-component read: the period-to-date metered balance.
    public int? UnitBalance { get; set; }
}

// ----- Migration preview -----

public sealed class MaxioMigrationPreviewEnvelope
{
    public MaxioMigrationPreview Migration { get; set; } = default!;
}

public sealed class MaxioMigrationPreview
{
    public long ProratedAdjustmentInCents { get; set; }
    public long ChargeInCents { get; set; }
    public long PaymentDueInCents { get; set; }
    public long CreditAppliedInCents { get; set; }
}

// ----- Errors -----

public sealed class MaxioErrorResponse
{
    [JsonPropertyName("errors")]
    public object? Errors { get; set; }
}
