using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace eShop.Subscriptions.API.Services;

/// <summary>
/// Direct-HTTP client for Maxio Advanced Billing. Basic auth and base address are configured
/// by the HttpClient factory (see Extensions.AddApplicationServices). Every response is checked
/// and non-success status codes are surfaced as <see cref="MaxioApiException"/>.
/// </summary>
public sealed class MaxioClient(HttpClient httpClient, IOptions<MaxioOptions> options, ILogger<MaxioClient> logger) : IMaxioClient
{
    private readonly MaxioOptions _options = options.Value;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    // ---------------- UC1: plans, customer, subscription ----------------

    public async Task<IReadOnlyList<MaxioProduct>> GetPlansAsync(CancellationToken cancellationToken = default)
    {
        // List products within the configured product family.
        var envelopes = await GetAsync<List<MaxioProductEnvelope>>(
            $"product_families/{_options.ProductFamilyId}/products.json", cancellationToken);
        return envelopes?.Select(e => e.Product).Where(p => p is not null).ToList() ?? [];
    }

    public async Task<MaxioCustomer?> LookupCustomerByReferenceAsync(string reference, CancellationToken cancellationToken = default)
    {
        // Lookup by the app-provided reference (eShop user id). 404 => no customer yet.
        using var response = await httpClient.GetAsync(
            $"customers/lookup.json?reference={Uri.EscapeDataString(reference)}", cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        await EnsureSuccessAsync(response, cancellationToken);
        var envelope = await response.Content.ReadFromJsonAsync<MaxioCustomerEnvelope>(JsonOptions, cancellationToken);
        return envelope?.Customer;
    }

    public async Task<MaxioCustomer> CreateCustomerAsync(string reference, string firstName, string lastName, string email, CancellationToken cancellationToken = default)
    {
        var body = new JsonObject
        {
            ["customer"] = new JsonObject
            {
                ["first_name"] = firstName,
                ["last_name"] = lastName,
                ["email"] = email,
                ["reference"] = reference,
            }
        };
        var envelope = await PostAsync<MaxioCustomerEnvelope>("customers.json", body, cancellationToken);
        return envelope!.Customer;
    }

    public async Task<MaxioSubscription> CreateSubscriptionAsync(int customerId, string productHandle, CancellationToken cancellationToken = default)
    {
        var body = new JsonObject
        {
            ["subscription"] = new JsonObject
            {
                ["product_handle"] = productHandle,
                ["customer_id"] = customerId,
                // Invoice/remittance collection: the first charge is placed on an invoice rather than
                // demanding a stored card, so the demo plans (no card capture) activate immediately.
                ["payment_collection_method"] = "remittance",
            }
        };
        var envelope = await PostAsync<MaxioSubscriptionEnvelope>("subscriptions.json", body, cancellationToken);
        return envelope!.Subscription;
    }

    public async Task<MaxioSubscription> GetSubscriptionAsync(int subscriptionId, CancellationToken cancellationToken = default)
    {
        var envelope = await GetAsync<MaxioSubscriptionEnvelope>($"subscriptions/{subscriptionId}.json", cancellationToken);
        return envelope!.Subscription;
    }

    public async Task<IReadOnlyList<MaxioSubscription>> GetCustomerSubscriptionsAsync(int customerId, CancellationToken cancellationToken = default)
    {
        var envelopes = await GetAsync<List<MaxioSubscriptionEnvelope>>(
            $"customers/{customerId}/subscriptions.json", cancellationToken);
        return envelopes?.Select(e => e.Subscription).Where(s => s is not null).ToList() ?? [];
    }

    // ---------------- UC2: usage ----------------

    public async Task<MaxioComponent> GetFamilyComponentAsync(int productFamilyId, int componentId, CancellationToken cancellationToken = default)
    {
        var envelope = await GetAsync<MaxioComponentEnvelope>(
            $"product_families/{productFamilyId}/components/{componentId}.json", cancellationToken);
        return envelope!.Component;
    }

    public async Task<MaxioUsage> RecordUsageAsync(int subscriptionId, string componentHandle, decimal quantity, string? memo, CancellationToken cancellationToken = default)
    {
        var usage = new JsonObject { ["quantity"] = quantity };
        if (!string.IsNullOrWhiteSpace(memo))
        {
            usage["memo"] = memo;
        }
        var body = new JsonObject { ["usage"] = usage };

        // Reference the component by handle so we never depend on a hardcoded numeric id at the call site.
        var envelope = await PostAsync<MaxioUsageEnvelope>(
            $"subscriptions/{subscriptionId}/components/handle:{componentHandle}/usages.json", body, cancellationToken);
        return envelope!.Usage;
    }

    public async Task<int> GetUsageBalanceAsync(int subscriptionId, string componentHandle, CancellationToken cancellationToken = default)
    {
        // The subscription-component read returns the period-to-date metered balance in unit_balance.
        var envelope = await GetAsync<MaxioComponentEnvelope>(
            $"subscriptions/{subscriptionId}/components/handle:{componentHandle}.json", cancellationToken);
        return envelope!.Component.UnitBalance ?? 0;
    }

    // ---------------- UC3: plan change ----------------

    public async Task<MaxioMigrationPreview> PreviewMigrationAsync(int subscriptionId, string targetProductHandle, CancellationToken cancellationToken = default)
    {
        var body = new JsonObject
        {
            ["migration"] = new JsonObject { ["product_handle"] = targetProductHandle }
        };
        var envelope = await PostAsync<MaxioMigrationPreviewEnvelope>(
            $"subscriptions/{subscriptionId}/migrations/preview.json", body, cancellationToken);
        return envelope!.Migration;
    }

    public async Task<MaxioSubscription> MigrateNowAsync(int subscriptionId, string targetProductHandle, CancellationToken cancellationToken = default)
    {
        // preserve_period = true keeps the billing period and issues a prorated charge/credit now.
        var body = new JsonObject
        {
            ["migration"] = new JsonObject
            {
                ["product_handle"] = targetProductHandle,
                ["preserve_period"] = true,
                ["include_initial_charge"] = false,
            }
        };
        var envelope = await PostAsync<MaxioSubscriptionEnvelope>(
            $"subscriptions/{subscriptionId}/migrations.json", body, cancellationToken);
        return envelope!.Subscription;
    }

    public async Task<MaxioSubscription> ScheduleProductChangeAsync(int subscriptionId, string targetProductHandle, CancellationToken cancellationToken = default)
    {
        // Delayed Product Change: the new product takes effect at the next renewal, with no proration.
        var body = new JsonObject
        {
            ["subscription"] = new JsonObject
            {
                ["product_handle"] = targetProductHandle,
                ["product_change_delayed"] = true,
            }
        };
        var envelope = await SendAsync<MaxioSubscriptionEnvelope>(
            HttpMethod.Put, $"subscriptions/{subscriptionId}.json", body, cancellationToken);
        return envelope!.Subscription;
    }

    // ---------------- UC4: lifecycle ----------------

    public async Task<MaxioSubscription> HoldAsync(int subscriptionId, CancellationToken cancellationToken = default)
    {
        var envelope = await PostAsync<MaxioSubscriptionEnvelope>(
            $"subscriptions/{subscriptionId}/hold.json", null, cancellationToken);
        return envelope!.Subscription;
    }

    public async Task<MaxioSubscription> ResumeAsync(int subscriptionId, CancellationToken cancellationToken = default)
    {
        var envelope = await PostAsync<MaxioSubscriptionEnvelope>(
            $"subscriptions/{subscriptionId}/resume.json", null, cancellationToken);
        return envelope!.Subscription;
    }

    public async Task<MaxioSubscription> CancelImmediatelyAsync(int subscriptionId, string? message, string? reasonCode, CancellationToken cancellationToken = default)
    {
        var body = BuildCancellationBody(message, reasonCode);
        var envelope = await SendAsync<MaxioSubscriptionEnvelope>(
            HttpMethod.Delete, $"subscriptions/{subscriptionId}.json", body, cancellationToken);
        return envelope!.Subscription;
    }

    public async Task DelayedCancelAsync(int subscriptionId, string? message, string? reasonCode, CancellationToken cancellationToken = default)
    {
        var body = BuildCancellationBody(message, reasonCode);
        // Returns a small Delayed-Cancellation message envelope, not a subscription.
        await SendAsync<JsonObject>(
            HttpMethod.Post, $"subscriptions/{subscriptionId}/delayed_cancel.json", body, cancellationToken);
    }

    public async Task<MaxioSubscription> ReactivateAsync(int subscriptionId, CancellationToken cancellationToken = default)
    {
        var envelope = await SendAsync<MaxioSubscriptionEnvelope>(
            HttpMethod.Put, $"subscriptions/{subscriptionId}/reactivate.json", null, cancellationToken);
        return envelope!.Subscription;
    }

    private static JsonObject? BuildCancellationBody(string? message, string? reasonCode)
    {
        if (string.IsNullOrWhiteSpace(message) && string.IsNullOrWhiteSpace(reasonCode))
        {
            return null;
        }
        var inner = new JsonObject();
        if (!string.IsNullOrWhiteSpace(message))
        {
            inner["cancellation_message"] = message;
        }
        if (!string.IsNullOrWhiteSpace(reasonCode))
        {
            inner["reason_code"] = reasonCode;
        }
        return new JsonObject { ["subscription"] = inner };
    }

    // ---------------- HTTP plumbing ----------------

    private Task<T?> GetAsync<T>(string path, CancellationToken cancellationToken) =>
        SendAsync<T>(HttpMethod.Get, path, null, cancellationToken);

    private Task<T?> PostAsync<T>(string path, JsonNode? body, CancellationToken cancellationToken) =>
        SendAsync<T>(HttpMethod.Post, path, body, cancellationToken);

    private async Task<T?> SendAsync<T>(HttpMethod method, string path, JsonNode? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
        }

        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Maxio request {Method} {Path} failed to complete", method, path);
            throw new MaxioApiException(null, "The billing provider is unreachable. Please try again.", [ex.Message]);
        }

        using (response)
        {
            await EnsureSuccessAsync(response, cancellationToken);

            if (response.StatusCode == HttpStatusCode.NoContent || response.Content.Headers.ContentLength == 0)
            {
                return default;
            }

            return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
        }
    }

    private async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var raw = await response.Content.ReadAsStringAsync(cancellationToken);
        var errors = ExtractErrors(raw);
        logger.LogWarning("Maxio returned {StatusCode} for {Path}: {Body}",
            (int)response.StatusCode, response.RequestMessage?.RequestUri, raw);

        var summary = errors.Count > 0
            ? string.Join("; ", errors)
            : $"Maxio request failed with status {(int)response.StatusCode}.";
        throw new MaxioApiException(response.StatusCode, summary, errors);
    }

    /// <summary>Extracts human-readable messages from Maxio's error body, which may be an array or an object of arrays.</summary>
    private static List<string> ExtractErrors(string body)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(body))
        {
            return result;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("errors", out var errorsElement))
            {
                CollectStrings(errorsElement, result);
            }
            else
            {
                CollectStrings(doc.RootElement, result);
            }
        }
        catch (JsonException)
        {
            result.Add(body);
        }

        return result;
    }

    private static void CollectStrings(JsonElement element, List<string> sink)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                sink.Add(element.GetString()!);
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    CollectStrings(item, sink);
                }
                break;
            case JsonValueKind.Object:
                foreach (var prop in element.EnumerateObject())
                {
                    CollectStrings(prop.Value, sink);
                }
                break;
        }
    }
}
