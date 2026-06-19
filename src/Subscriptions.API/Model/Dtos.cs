using System.ComponentModel;

namespace eShop.Subscriptions.API.Model;

/// <summary>A subscribable plan as shown on the storefront (UC1 step 1).</summary>
public record PlanDto(
    string Handle,
    int Id,
    string Name,
    string? Description,
    long PriceInCents,
    decimal Price,
    int Interval,
    string IntervalUnit,
    bool RequiresPaymentMethod);

/// <summary>Request to subscribe. Product handle defaults to the configured default plan.</summary>
public record SubscribeRequest(string? ProductHandle = null);

/// <summary>A subscription as reflected back to the customer (UC1 success state, UC4 read-back).</summary>
public record SubscriptionDto(
    int SubscriptionId,
    int CustomerId,
    string ProductHandle,
    string? ProductName,
    string State,
    long PriceInCents,
    decimal Price,
    long CurrentBillingAmountInCents,
    bool CancelAtEndOfPeriod,
    DateTimeOffset? CurrentPeriodEndsAt,
    DateTimeOffset? NextAssessmentAt);

/// <summary>Report a quantity of metered usage against a subscription (UC2).</summary>
public record UsageReportRequest(
    decimal Quantity,
    string? Memo = null,
    /// <summary>Optional idempotency key; a repeat with the same key is not re-billed.</summary>
    string? IdempotencyKey = null);

public record UsageReportResponse(
    long UsageId,
    decimal Quantity,
    int PeriodToDateBalance,
    bool Duplicate,
    string Message);

public record UsageTotalResponse(int PeriodToDateBalance, string ComponentHandle);

/// <summary>UC3 plan-change preview / commit. Timing is "now" (prorate) or "renewal" (deferred).</summary>
public record PlanChangePreviewResponse(
    string OldProductHandle,
    string NewProductHandle,
    string Timing,
    long ProratedAdjustmentInCents,
    long ChargeInCents,
    long PaymentDueInCents,
    long CreditAppliedInCents,
    long NewPlanPriceInCents,
    DateTimeOffset? EffectiveDate);

public record PlanChangeRequest(
    string TargetProductHandle,
    [property: DefaultValue("now")] string Timing = "now",
    /// <summary>The charge amount from the preview; if it no longer matches, the commit is rejected as stale.</summary>
    long? ExpectedChargeInCents = null);

public record PlanChangeResult(
    int SubscriptionId,
    string OldProductHandle,
    string NewProductHandle,
    string Timing,
    long AppliedChargeInCents,
    DateTimeOffset? EffectiveDate);

/// <summary>UC4 lifecycle action.</summary>
public record LifecycleRequest(
    string Action,
    [property: DefaultValue("immediate")] string Timing = "immediate",
    string? Reason = null);

public record LifecycleResult(
    int SubscriptionId,
    string OldState,
    string NewState,
    bool CancelAtEndOfPeriod,
    DateTimeOffset? EffectiveDate);
