namespace eShop.Subscriptions.API;

/// <summary>
/// Typed configuration for the Maxio Advanced Billing integration.
/// Bound from the "Maxio" configuration section. Only <see cref="ApiKey"/> is
/// sensitive and must come from user-secrets / AppHost parameters — never source control.
/// </summary>
public class MaxioOptions
{
    /// <summary>Maxio (Chargify) API key, used as the Basic auth username with password "x".</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>The Advanced Billing site subdomain, e.g. "apimatic-hackathon".</summary>
    public string Subdomain { get; set; } = string.Empty;

    /// <summary>Hosting environment: "US" (chargify.com) or "EU" (ebilling.maxio.com).</summary>
    public string Environment { get; set; } = "US";

    // --- Seeded demo entities (handles are stable; IDs are sandbox metadata) ---
    public string ProductFamilyHandle { get; set; } = string.Empty;
    public int ProductFamilyId { get; set; }

    public string DefaultProductHandle { get; set; } = string.Empty;
    public int DefaultProductId { get; set; }

    public string AlternateProductHandle { get; set; } = string.Empty;
    public int AlternateProductId { get; set; }

    public string MeteredComponentHandle { get; set; } = string.Empty;
    public int MeteredComponentId { get; set; }

    /// <summary>Builds the base URL for the configured site and environment.</summary>
    public Uri BuildBaseAddress()
    {
        var host = string.Equals(Environment, "EU", StringComparison.OrdinalIgnoreCase)
            ? $"https://{Subdomain}.ebilling.maxio.com"
            : $"https://{Subdomain}.chargify.com";
        return new Uri(host, UriKind.Absolute);
    }
}
