using System.ComponentModel.DataAnnotations;

namespace eShop.Subscriptions.API.Model;

/// <summary>
/// Records a usage report that was forwarded to Maxio, keyed by an idempotency key so a
/// redelivered report (e.g. event-bus redelivery) is recognized and not billed twice (AC-12).
/// </summary>
public class UsageRecord
{
    public int Id { get; set; }

    [Required]
    public string IdempotencyKey { get; set; } = string.Empty;

    public int MaxioSubscriptionId { get; set; }

    /// <summary>The Maxio usage id returned on the first (authoritative) report.</summary>
    public long MaxioUsageId { get; set; }

    public decimal Quantity { get; set; }

    public DateTime CreatedAt { get; set; }
}
