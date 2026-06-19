using System.Net.Http.Json;

namespace eShop.WebApp.Services;

/// <summary>
/// Typed client for Subscriptions.API. The user's bearer token is forwarded by the
/// HttpClient's AddAuthToken() handler; the API version is appended by AddApiVersion().
/// </summary>
public class SubscriptionsService(HttpClient httpClient)
{
    private const string BaseUrl = "api/subscriptions/";

    public async Task<PlanInfo[]> GetPlansAsync()
        => await httpClient.GetFromJsonAsync<PlanInfo[]>($"{BaseUrl}plans") ?? [];

    public async Task<SubscriptionInfo[]> GetMineAsync()
        => await httpClient.GetFromJsonAsync<SubscriptionInfo[]>($"{BaseUrl}mine") ?? [];

    public async Task<SubscriptionInfo?> SubscribeAsync(string? productHandle)
    {
        var response = await httpClient.PostAsJsonAsync(BaseUrl, new { productHandle });
        await EnsureOkAsync(response);
        return await response.Content.ReadFromJsonAsync<SubscriptionInfo>();
    }

    public async Task<UsageResult?> ReportUsageAsync(int subscriptionId, decimal quantity, string? memo, string? idempotencyKey = null)
    {
        var response = await httpClient.PostAsJsonAsync($"{BaseUrl}{subscriptionId}/usage",
            new { quantity, memo, idempotencyKey });
        await EnsureOkAsync(response);
        return await response.Content.ReadFromJsonAsync<UsageResult>();
    }

    public async Task<UsageTotalInfo?> GetUsageAsync(int subscriptionId)
        => await httpClient.GetFromJsonAsync<UsageTotalInfo>($"{BaseUrl}{subscriptionId}/usage");

    public async Task<PlanChangePreviewInfo?> PreviewPlanChangeAsync(int subscriptionId, string targetProductHandle, string timing)
    {
        var response = await httpClient.PostAsJsonAsync($"{BaseUrl}{subscriptionId}/plan-change/preview",
            new { targetProductHandle, timing });
        await EnsureOkAsync(response);
        return await response.Content.ReadFromJsonAsync<PlanChangePreviewInfo>();
    }

    public async Task<PlanChangeResultInfo?> CommitPlanChangeAsync(int subscriptionId, string targetProductHandle, string timing, long? expectedChargeInCents)
    {
        var response = await httpClient.PostAsJsonAsync($"{BaseUrl}{subscriptionId}/plan-change",
            new { targetProductHandle, timing, expectedChargeInCents });
        await EnsureOkAsync(response);
        return await response.Content.ReadFromJsonAsync<PlanChangeResultInfo>();
    }

    public async Task<LifecycleResultInfo?> LifecycleAsync(int subscriptionId, string action, string timing, string? reason)
    {
        var response = await httpClient.PostAsJsonAsync($"{BaseUrl}{subscriptionId}/lifecycle",
            new { action, timing, reason });
        await EnsureOkAsync(response);
        return await response.Content.ReadFromJsonAsync<LifecycleResultInfo>();
    }

    private static async Task EnsureOkAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync();
        throw new SubscriptionsServiceException($"Request failed ({(int)response.StatusCode}): {body}");
    }
}

public sealed class SubscriptionsServiceException(string message) : Exception(message);

public record PlanInfo(
    string Handle, int Id, string Name, string? Description,
    long PriceInCents, decimal Price, int Interval, string IntervalUnit, bool RequiresPaymentMethod);

public record SubscriptionInfo(
    int SubscriptionId, int CustomerId, string ProductHandle, string? ProductName, string State,
    long PriceInCents, decimal Price, long CurrentBillingAmountInCents, bool CancelAtEndOfPeriod,
    DateTimeOffset? CurrentPeriodEndsAt, DateTimeOffset? NextAssessmentAt);

public record UsageResult(long UsageId, decimal Quantity, int PeriodToDateBalance, bool Duplicate, string Message);

public record UsageTotalInfo(int PeriodToDateBalance, string ComponentHandle);

public record PlanChangePreviewInfo(
    string OldProductHandle, string NewProductHandle, string Timing,
    long ProratedAdjustmentInCents, long ChargeInCents, long PaymentDueInCents,
    long CreditAppliedInCents, long NewPlanPriceInCents, DateTimeOffset? EffectiveDate);

public record PlanChangeResultInfo(
    int SubscriptionId, string OldProductHandle, string NewProductHandle, string Timing,
    long AppliedChargeInCents, DateTimeOffset? EffectiveDate);

public record LifecycleResultInfo(
    int SubscriptionId, string OldState, string NewState, bool CancelAtEndOfPeriod, DateTimeOffset? EffectiveDate);
