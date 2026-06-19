namespace eShop.Subscriptions.API.Infrastructure.EntityConfigurations;

class UserSubscriptionEntityTypeConfiguration : IEntityTypeConfiguration<UserSubscription>
{
    public void Configure(EntityTypeBuilder<UserSubscription> builder)
    {
        builder.ToTable("UserSubscriptions");

        builder.Property(s => s.UserId).HasMaxLength(200);
        builder.Property(s => s.ProductHandle).HasMaxLength(100);
        builder.Property(s => s.State).HasMaxLength(50);

        builder.HasIndex(s => s.UserId);
        // One eShop user maps to at most one Maxio subscription in this demo.
        builder.HasIndex(s => s.MaxioSubscriptionId).IsUnique();
    }
}
