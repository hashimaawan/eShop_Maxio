namespace eShop.Subscriptions.API.Infrastructure;

/// <summary>
/// No-op seeder. The subscription domain has no static seed data — the billing entities
/// live in Maxio (seeded by UC0), and user mappings are created at subscribe time. Exists
/// so the context participates in the shared AddMigration pipeline like other eShop services.
/// </summary>
public class SubscriptionsContextSeed : IDbSeeder<SubscriptionsContext>
{
    public Task SeedAsync(SubscriptionsContext context) => Task.CompletedTask;
}
