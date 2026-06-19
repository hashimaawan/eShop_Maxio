namespace eShop.Subscriptions.API.Services;

/// <summary>
/// The single integration point with Maxio Advanced Billing. Nothing else in the service
/// talks to Maxio directly. All calls are issued as direct HTTP requests over a typed
/// <see cref="HttpClient"/> and normalize failures into <see cref="MaxioApiException"/>.
/// </summary>
public interface IMaxioClient
{
    // UC1 — plans & subscribe
    Task<IReadOnlyList<MaxioProduct>> GetPlansAsync(CancellationToken cancellationToken = default);
    Task<MaxioCustomer?> LookupCustomerByReferenceAsync(string reference, CancellationToken cancellationToken = default);
    Task<MaxioCustomer> CreateCustomerAsync(string reference, string firstName, string lastName, string email, CancellationToken cancellationToken = default);
    Task<MaxioSubscription> CreateSubscriptionAsync(int customerId, string productHandle, CancellationToken cancellationToken = default);
    Task<MaxioSubscription> GetSubscriptionAsync(int subscriptionId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MaxioSubscription>> GetCustomerSubscriptionsAsync(int customerId, CancellationToken cancellationToken = default);

    // UC2 — pay-as-you-go usage
    Task<MaxioComponent> GetFamilyComponentAsync(int productFamilyId, int componentId, CancellationToken cancellationToken = default);
    Task<MaxioUsage> RecordUsageAsync(int subscriptionId, string componentHandle, decimal quantity, string? memo, CancellationToken cancellationToken = default);
    Task<int> GetUsageBalanceAsync(int subscriptionId, string componentHandle, CancellationToken cancellationToken = default);

    // UC3 — plan change
    Task<MaxioMigrationPreview> PreviewMigrationAsync(int subscriptionId, string targetProductHandle, CancellationToken cancellationToken = default);
    Task<MaxioSubscription> MigrateNowAsync(int subscriptionId, string targetProductHandle, CancellationToken cancellationToken = default);
    Task<MaxioSubscription> ScheduleProductChangeAsync(int subscriptionId, string targetProductHandle, CancellationToken cancellationToken = default);

    // UC4 — lifecycle
    Task<MaxioSubscription> HoldAsync(int subscriptionId, CancellationToken cancellationToken = default);
    Task<MaxioSubscription> ResumeAsync(int subscriptionId, CancellationToken cancellationToken = default);
    Task<MaxioSubscription> CancelImmediatelyAsync(int subscriptionId, string? message, string? reasonCode, CancellationToken cancellationToken = default);
    Task DelayedCancelAsync(int subscriptionId, string? message, string? reasonCode, CancellationToken cancellationToken = default);
    Task<MaxioSubscription> ReactivateAsync(int subscriptionId, CancellationToken cancellationToken = default);
}
