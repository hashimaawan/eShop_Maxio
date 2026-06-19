namespace eShop.Subscriptions.API.Infrastructure.EntityConfigurations;

class UsageRecordEntityTypeConfiguration : IEntityTypeConfiguration<UsageRecord>
{
    public void Configure(EntityTypeBuilder<UsageRecord> builder)
    {
        builder.ToTable("UsageRecords");

        builder.Property(u => u.IdempotencyKey).HasMaxLength(200);
        builder.Property(u => u.Quantity).HasColumnType("numeric(18,4)");

        builder.HasIndex(u => u.IdempotencyKey).IsUnique();
    }
}
