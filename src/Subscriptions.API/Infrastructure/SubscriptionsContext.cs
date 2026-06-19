using eShop.Subscriptions.API.Infrastructure.EntityConfigurations;

namespace eShop.Subscriptions.API.Infrastructure;

/// <summary>
/// Persists the user ↔ Maxio mapping and hosts the integration-event outbox
/// (<see cref="IntegrationEventLogExtensions.UseIntegrationEventLogs"/>) so lifecycle
/// events are committed atomically with the mapping and retried until delivered.
/// </summary>
public class SubscriptionsContext : DbContext
{
    public SubscriptionsContext(DbContextOptions<SubscriptionsContext> options) : base(options)
    {
    }

    public DbSet<UserSubscription> UserSubscriptions => Set<UserSubscription>();
    public DbSet<UsageRecord> UsageRecords => Set<UsageRecord>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("subscriptions");
        builder.ApplyConfiguration(new UserSubscriptionEntityTypeConfiguration());
        builder.ApplyConfiguration(new UsageRecordEntityTypeConfiguration());

        // Add the outbox table to this context.
        builder.UseIntegrationEventLogs();
    }
}
