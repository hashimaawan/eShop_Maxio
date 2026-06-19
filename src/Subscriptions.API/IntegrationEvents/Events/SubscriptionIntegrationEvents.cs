namespace eShop.Subscriptions.API.IntegrationEvents.Events;

// Integration events published onto the eShop RabbitMQ event bus when a subscription's
// state meaningfully changes. Past-tense names: an event is something that has happened.

/// <summary>A user enrolled in a plan (UC1).</summary>
public record SubscriptionActivatedIntegrationEvent(
    string UserId,
    int MaxioCustomerId,
    int SubscriptionId,
    string ProductHandle,
    string State) : IntegrationEvent;

/// <summary>A subscription moved between plans (UC3).</summary>
public record SubscriptionPlanChangedIntegrationEvent(
    string UserId,
    int SubscriptionId,
    string OldProductHandle,
    string NewProductHandle,
    bool Prorated) : IntegrationEvent;

/// <summary>A subscription changed lifecycle state — paused/resumed/canceled/reactivated (UC4).</summary>
public record SubscriptionStateChangedIntegrationEvent(
    string UserId,
    int SubscriptionId,
    string OldState,
    string NewState) : IntegrationEvent;
