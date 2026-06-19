using System.ComponentModel.DataAnnotations;

namespace eShop.Subscriptions.API.Model;

/// <summary>
/// The eShop-side cache of the link between an eShop user (JWT <c>sub</c>) and the
/// Maxio customer + subscription it maps to. Maxio remains the source of truth; this
/// row exists so eShop can answer "/mine" and de-duplicate the provider-side customer.
/// </summary>
public class UserSubscription
{
    public int Id { get; set; }

    /// <summary>eShop user identity (JWT <c>sub</c> claim).</summary>
    [Required]
    public string UserId { get; set; } = string.Empty;

    /// <summary>Maxio customer id created/looked-up for this user.</summary>
    public int MaxioCustomerId { get; set; }

    /// <summary>Maxio subscription id.</summary>
    public int MaxioSubscriptionId { get; set; }

    /// <summary>Last-known product handle for the subscription.</summary>
    public string ProductHandle { get; set; } = string.Empty;

    /// <summary>Last-known Maxio state (active, on_hold, canceled, …).</summary>
    public string State { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
