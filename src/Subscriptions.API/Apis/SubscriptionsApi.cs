using System.ComponentModel;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using eShop.Subscriptions.API.Services;

namespace eShop.Subscriptions.API;

public static class SubscriptionsApi
{
    public static IEndpointRouteBuilder MapSubscriptionsApi(this IEndpointRouteBuilder app)
    {
        var vApi = app.NewVersionedApi("Subscriptions");
        var api = vApi.MapGroup("api/subscriptions").HasApiVersion(1.0);

        // UC1 step 1 — anonymous plan listing.
        api.MapGet("/plans", GetPlans)
           .AllowAnonymous()
           .WithName("ListPlans")
           .WithSummary("List subscription plans")
           .WithDescription("Returns the catalog of available recurring plans with price and billing interval.");

        // Everything else acts on a specific user's billing state and requires auth.
        var authed = api.MapGroup(string.Empty).RequireAuthorization();

        authed.MapPost("/", Subscribe)
              .WithName("Subscribe")
              .WithSummary("Subscribe to a plan");

        authed.MapGet("/mine", GetMine)
              .WithName("GetMySubscriptions")
              .WithSummary("List the authenticated user's subscriptions");

        authed.MapPost("/{subscriptionId:int}/usage", ReportUsage)
              .WithName("ReportUsage")
              .WithSummary("Report metered usage against a subscription");

        authed.MapGet("/{subscriptionId:int}/usage", GetUsage)
              .WithName("GetUsageTotal")
              .WithSummary("Read the period-to-date metered usage total");

        authed.MapPost("/{subscriptionId:int}/plan-change/preview", PreviewPlanChange)
              .WithName("PreviewPlanChange")
              .WithSummary("Preview the cost of a plan change");

        authed.MapPost("/{subscriptionId:int}/plan-change", CommitPlanChange)
              .WithName("CommitPlanChange")
              .WithSummary("Commit a plan change");

        authed.MapPost("/{subscriptionId:int}/lifecycle", Lifecycle)
              .WithName("Lifecycle")
              .WithSummary("Pause / resume / cancel / reactivate a subscription");

        return app;
    }

    // ---------------- UC1: plans ----------------

    public static async Task<Results<Ok<List<PlanDto>>, ProblemHttpResult>> GetPlans(
        [AsParameters] SubscriptionsServices services,
        CancellationToken cancellationToken)
    {
        try
        {
            var products = await services.Maxio.GetPlansAsync(cancellationToken);
            var plans = products
                .Select(p => new PlanDto(p.Handle, p.Id, p.Name, p.Description, p.PriceInCents,
                    p.PriceInCents / 100m, p.Interval, p.IntervalUnit, p.RequireCreditCard))
                .ToList();
            return TypedResults.Ok(plans);
        }
        catch (MaxioApiException ex)
        {
            return Problem(ex);
        }
    }

    // ---------------- UC1: subscribe ----------------

    public static async Task<IResult> Subscribe(
        [AsParameters] SubscriptionsServices services,
        SubscribeRequest? request,
        CancellationToken cancellationToken)
    {
        var userId = services.Identity.GetUserIdentity();
        if (string.IsNullOrEmpty(userId))
        {
            return TypedResults.Unauthorized();
        }

        var productHandle = string.IsNullOrWhiteSpace(request?.ProductHandle)
            ? services.Options.Value.DefaultProductHandle
            : request!.ProductHandle!.Trim();

        // Validate the plan before any provider call (AC-14).
        if (!IsKnownPlan(services.Options.Value, productHandle))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["productHandle"] = [$"'{productHandle}' is not an available plan."]
            });
        }

        try
        {
            // If the user already holds an active subscription to this plan locally, return it (no duplicate).
            var existing = await services.Context.UserSubscriptions
                .Where(s => s.UserId == userId && s.ProductHandle == productHandle)
                .OrderByDescending(s => s.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (existing is not null && IsLiveState(existing.State))
            {
                var current = await services.Maxio.GetSubscriptionAsync(existing.MaxioSubscriptionId, cancellationToken);
                return TypedResults.Ok(ToDto(current));
            }

            // Idempotent customer: reuse the Maxio customer keyed by the eShop user id (AC-03).
            var customer = await EnsureCustomerAsync(services, userId, cancellationToken);

            // Provider is the source of truth — create there first. If this throws, nothing is persisted (AC-15).
            var subscription = await services.Maxio.CreateSubscriptionAsync(customer.Id, productHandle, cancellationToken);

            // Persist the mapping + activation event atomically through the outbox (AC-11).
            var now = DateTime.UtcNow;
            services.Context.UserSubscriptions.Add(new UserSubscription
            {
                UserId = userId,
                MaxioCustomerId = customer.Id,
                MaxioSubscriptionId = subscription.Id,
                ProductHandle = subscription.Product?.Handle ?? productHandle,
                State = subscription.State,
                CreatedAt = now,
                UpdatedAt = now,
            });

            var evt = new SubscriptionActivatedIntegrationEvent(
                userId, customer.Id, subscription.Id, subscription.Product?.Handle ?? productHandle, subscription.State);
            await services.EventService.SaveEventAndSubscriptionsContextChangesAsync(evt);
            await services.EventService.PublishThroughEventBusAsync(evt);

            return TypedResults.Ok(ToDto(subscription));
        }
        catch (MaxioApiException ex)
        {
            return Problem(ex);
        }
    }

    // ---------------- UC1: my subscriptions ----------------

    public static async Task<IResult> GetMine(
        [AsParameters] SubscriptionsServices services,
        CancellationToken cancellationToken)
    {
        var userId = services.Identity.GetUserIdentity();
        if (string.IsNullOrEmpty(userId))
        {
            return TypedResults.Unauthorized();
        }

        try
        {
            // Maxio is the source of truth: resolve the customer by reference, then read their subscriptions.
            var customer = await services.Maxio.LookupCustomerByReferenceAsync(userId, cancellationToken);
            if (customer is null)
            {
                return TypedResults.Ok(new List<SubscriptionDto>());
            }

            var subscriptions = await services.Maxio.GetCustomerSubscriptionsAsync(customer.Id, cancellationToken);
            var dtos = subscriptions.Select(ToDto).ToList();
            return TypedResults.Ok(dtos);
        }
        catch (MaxioApiException ex)
        {
            return Problem(ex);
        }
    }

    // ---------------- UC2: usage ----------------

    public static async Task<IResult> ReportUsage(
        [AsParameters] SubscriptionsServices services,
        [FromServices] IMeteredComponentValidator meteredValidator,
        int subscriptionId,
        UsageReportRequest request,
        CancellationToken cancellationToken)
    {
        var (authResult, _) = await AuthorizeSubscriptionAsync(services, subscriptionId, cancellationToken);
        if (authResult is not null)
        {
            return authResult;
        }

        if (request is null || request.Quantity == 0)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["quantity"] = ["Quantity must be a non-zero value."]
            });
        }

        try
        {
            // Refuse to record usage unless the configured component is metered (AC, UC2 precondition).
            // A configuration error here must NOT send anything to the provider.
            await meteredValidator.EnsureMeteredAsync(cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            services.Logger.LogError(ex, "Metered component misconfiguration — refusing to record usage.");
            return TypedResults.Problem(title: "Usage component is misconfigured", detail: ex.Message,
                statusCode: StatusCodes.Status500InternalServerError);
        }
        catch (MaxioApiException ex)
        {
            return Problem(ex);
        }

        var componentHandle = services.Options.Value.MeteredComponentHandle;

        try
        {
            // Idempotency: a repeat with the same key is acknowledged but not re-billed (AC-12).
            if (!string.IsNullOrWhiteSpace(request.IdempotencyKey))
            {
                var prior = await services.Context.UsageRecords
                    .FirstOrDefaultAsync(u => u.IdempotencyKey == request.IdempotencyKey, cancellationToken);
                if (prior is not null)
                {
                    var balance = await services.Maxio.GetUsageBalanceAsync(subscriptionId, componentHandle, cancellationToken);
                    return TypedResults.Ok(new UsageReportResponse(prior.MaxioUsageId, prior.Quantity, balance, true,
                        "Duplicate usage report ignored; not billed again."));
                }
            }

            var usage = await services.Maxio.RecordUsageAsync(subscriptionId, componentHandle, request.Quantity, request.Memo, cancellationToken);

            if (!string.IsNullOrWhiteSpace(request.IdempotencyKey))
            {
                services.Context.UsageRecords.Add(new UsageRecord
                {
                    IdempotencyKey = request.IdempotencyKey,
                    MaxioSubscriptionId = subscriptionId,
                    MaxioUsageId = usage.Id,
                    Quantity = request.Quantity,
                    CreatedAt = DateTime.UtcNow,
                });
                await services.Context.SaveChangesAsync(cancellationToken);
            }

            var total = await services.Maxio.GetUsageBalanceAsync(subscriptionId, componentHandle, cancellationToken);
            return TypedResults.Ok(new UsageReportResponse(usage.Id, request.Quantity, total, false,
                "Usage recorded; it will appear on the next renewal invoice."));
        }
        catch (MaxioApiException ex)
        {
            return Problem(ex);
        }
    }

    public static async Task<IResult> GetUsage(
        [AsParameters] SubscriptionsServices services,
        int subscriptionId,
        CancellationToken cancellationToken)
    {
        var (authResult, _) = await AuthorizeSubscriptionAsync(services, subscriptionId, cancellationToken);
        if (authResult is not null)
        {
            return authResult;
        }

        try
        {
            var componentHandle = services.Options.Value.MeteredComponentHandle;
            var balance = await services.Maxio.GetUsageBalanceAsync(subscriptionId, componentHandle, cancellationToken);
            return TypedResults.Ok(new UsageTotalResponse(balance, componentHandle));
        }
        catch (MaxioApiException ex)
        {
            return Problem(ex);
        }
    }

    // ---------------- UC3: plan change ----------------

    public static async Task<IResult> PreviewPlanChange(
        [AsParameters] SubscriptionsServices services,
        int subscriptionId,
        PlanChangeRequest request,
        CancellationToken cancellationToken)
    {
        var (authResult, mapping) = await AuthorizeSubscriptionAsync(services, subscriptionId, cancellationToken);
        if (authResult is not null)
        {
            return authResult;
        }

        var validation = ValidatePlanChange(services.Options.Value, request);
        if (validation is not null)
        {
            return validation;
        }

        var timing = NormalizeTiming(request.Timing);

        try
        {
            var subscription = await services.Maxio.GetSubscriptionAsync(subscriptionId, cancellationToken);
            var oldHandle = subscription.Product?.Handle ?? mapping?.ProductHandle ?? string.Empty;

            var plans = await services.Maxio.GetPlansAsync(cancellationToken);
            var newPlanPrice = plans
                .FirstOrDefault(p => string.Equals(p.Handle, request.TargetProductHandle, StringComparison.OrdinalIgnoreCase))
                ?.PriceInCents ?? 0;

            if (timing == "renewal")
            {
                // Deferred change: no proration; the new plan price applies from the next period.
                return TypedResults.Ok(new PlanChangePreviewResponse(oldHandle, request.TargetProductHandle, "renewal",
                    0, 0, 0, 0, newPlanPrice, subscription.CurrentPeriodEndsAt));
            }

            var preview = await services.Maxio.PreviewMigrationAsync(subscriptionId, request.TargetProductHandle, cancellationToken);
            return TypedResults.Ok(new PlanChangePreviewResponse(oldHandle, request.TargetProductHandle, "now",
                preview.ProratedAdjustmentInCents, preview.ChargeInCents, preview.PaymentDueInCents,
                preview.CreditAppliedInCents, newPlanPrice, DateTimeOffset.UtcNow));
        }
        catch (MaxioApiException ex)
        {
            return Problem(ex);
        }
    }

    public static async Task<IResult> CommitPlanChange(
        [AsParameters] SubscriptionsServices services,
        int subscriptionId,
        PlanChangeRequest request,
        CancellationToken cancellationToken)
    {
        var (authResult, mapping) = await AuthorizeSubscriptionAsync(services, subscriptionId, cancellationToken);
        if (authResult is not null)
        {
            return authResult;
        }

        var validation = ValidatePlanChange(services.Options.Value, request);
        if (validation is not null)
        {
            return validation;
        }

        var userId = services.Identity.GetUserIdentity()!;
        var timing = NormalizeTiming(request.Timing);

        try
        {
            var before = await services.Maxio.GetSubscriptionAsync(subscriptionId, cancellationToken);
            var oldHandle = before.Product?.Handle ?? mapping?.ProductHandle ?? string.Empty;

            MaxioSubscription after;
            long appliedCharge;
            DateTimeOffset? effective;

            if (timing == "renewal")
            {
                after = await services.Maxio.ScheduleProductChangeAsync(subscriptionId, request.TargetProductHandle, cancellationToken);
                appliedCharge = 0;
                effective = before.CurrentPeriodEndsAt;
            }
            else
            {
                // Guard against a stale preview: re-preview and reject if the charge moved (AC-07b).
                if (request.ExpectedChargeInCents is long expected)
                {
                    var fresh = await services.Maxio.PreviewMigrationAsync(subscriptionId, request.TargetProductHandle, cancellationToken);
                    if (fresh.ChargeInCents != expected)
                    {
                        return TypedResults.Conflict(new
                        {
                            error = "stale_preview",
                            message = "The previewed charge no longer matches the current charge. Re-preview before committing.",
                            previewedChargeInCents = expected,
                            currentChargeInCents = fresh.ChargeInCents,
                        });
                    }
                }

                after = await services.Maxio.MigrateNowAsync(subscriptionId, request.TargetProductHandle, cancellationToken);
                appliedCharge = after.ProductPriceInCents;
                effective = DateTimeOffset.UtcNow;
            }

            await UpdateMappingAndPublishPlanChangeAsync(services, userId, subscriptionId, oldHandle,
                request.TargetProductHandle, after, timing == "now", cancellationToken);

            return TypedResults.Ok(new PlanChangeResult(subscriptionId, oldHandle, request.TargetProductHandle,
                timing, appliedCharge, effective));
        }
        catch (MaxioApiException ex)
        {
            return Problem(ex);
        }
    }

    // ---------------- UC4: lifecycle ----------------

    public static async Task<IResult> Lifecycle(
        [AsParameters] SubscriptionsServices services,
        int subscriptionId,
        LifecycleRequest request,
        CancellationToken cancellationToken)
    {
        var (authResult, mapping) = await AuthorizeSubscriptionAsync(services, subscriptionId, cancellationToken);
        if (authResult is not null)
        {
            return authResult;
        }

        var action = request?.Action?.Trim().ToLowerInvariant();
        if (action is not ("pause" or "resume" or "cancel" or "reactivate"))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["action"] = ["Action must be one of: pause, resume, cancel, reactivate."]
            });
        }

        var userId = services.Identity.GetUserIdentity()!;

        try
        {
            var before = await services.Maxio.GetSubscriptionAsync(subscriptionId, cancellationToken);
            var oldState = before.State;

            MaxioSubscription after;
            bool cancelAtEndOfPeriod = false;
            DateTimeOffset? effective = DateTimeOffset.UtcNow;

            switch (action)
            {
                case "pause":
                    after = await services.Maxio.HoldAsync(subscriptionId, cancellationToken);
                    break;
                case "resume":
                    after = await services.Maxio.ResumeAsync(subscriptionId, cancellationToken);
                    break;
                case "reactivate":
                    after = await services.Maxio.ReactivateAsync(subscriptionId, cancellationToken);
                    break;
                default: // cancel
                    var endOfPeriod = string.Equals(request!.Timing?.Trim(), "end_of_period", StringComparison.OrdinalIgnoreCase);
                    if (endOfPeriod)
                    {
                        // Defer termination to the period boundary (AC-10).
                        await services.Maxio.DelayedCancelAsync(subscriptionId, request.Reason, null, cancellationToken);
                        after = await services.Maxio.GetSubscriptionAsync(subscriptionId, cancellationToken);
                        cancelAtEndOfPeriod = true;
                        effective = after.CurrentPeriodEndsAt;
                    }
                    else
                    {
                        after = await services.Maxio.CancelImmediatelyAsync(subscriptionId, request.Reason, null, cancellationToken);
                    }
                    break;
            }

            await UpdateMappingAndPublishStateChangeAsync(services, userId, subscriptionId, oldState, after.State, cancellationToken);

            return TypedResults.Ok(new LifecycleResult(subscriptionId, oldState, after.State,
                cancelAtEndOfPeriod || after.CancelAtEndOfPeriod, effective));
        }
        catch (MaxioApiException ex)
        {
            return Problem(ex);
        }
    }

    // ---------------- helpers ----------------

    private static async Task<MaxioCustomer> EnsureCustomerAsync(SubscriptionsServices services, string userId, CancellationToken cancellationToken)
    {
        var customer = await services.Maxio.LookupCustomerByReferenceAsync(userId, cancellationToken);
        if (customer is not null)
        {
            return customer;
        }

        var email = services.Identity.GetUserEmail();
        if (string.IsNullOrWhiteSpace(email))
        {
            email = $"{userId}@users.eshop.local";
        }

        var name = services.Identity.GetUserName() ?? "eShop Customer";
        var parts = name.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var firstName = parts.Length > 0 ? parts[0] : "eShop";
        var lastName = parts.Length > 1 ? parts[1] : "Customer";

        return await services.Maxio.CreateCustomerAsync(userId, firstName, lastName, email, cancellationToken);
    }

    /// <summary>Loads the local mapping and enforces that the caller owns the subscription (or is admin).</summary>
    private static async Task<(IResult? Result, UserSubscription? Mapping)> AuthorizeSubscriptionAsync(
        SubscriptionsServices services, int subscriptionId, CancellationToken cancellationToken)
    {
        var userId = services.Identity.GetUserIdentity();
        if (string.IsNullOrEmpty(userId))
        {
            return (TypedResults.Unauthorized(), null);
        }

        var mapping = await services.Context.UserSubscriptions
            .FirstOrDefaultAsync(s => s.MaxioSubscriptionId == subscriptionId, cancellationToken);

        if (mapping is null)
        {
            // Unknown to eShop: only an admin may act on an arbitrary subscription.
            return services.Identity.IsAdmin()
                ? (null, null)
                : (TypedResults.NotFound(new { message = $"Subscription {subscriptionId} was not found for this user." }), null);
        }

        if (mapping.UserId != userId && !services.Identity.IsAdmin())
        {
            return (TypedResults.Forbid(), null);
        }

        return (null, mapping);
    }

    private static async Task UpdateMappingAndPublishStateChangeAsync(
        SubscriptionsServices services, string userId, int subscriptionId, string oldState, string newState, CancellationToken cancellationToken)
    {
        var mapping = await services.Context.UserSubscriptions
            .FirstOrDefaultAsync(s => s.MaxioSubscriptionId == subscriptionId, cancellationToken);
        if (mapping is not null)
        {
            mapping.State = newState;
            mapping.UpdatedAt = DateTime.UtcNow;
        }

        var evt = new SubscriptionStateChangedIntegrationEvent(mapping?.UserId ?? userId, subscriptionId, oldState, newState);
        await services.EventService.SaveEventAndSubscriptionsContextChangesAsync(evt);
        await services.EventService.PublishThroughEventBusAsync(evt);
    }

    private static async Task UpdateMappingAndPublishPlanChangeAsync(
        SubscriptionsServices services, string userId, int subscriptionId, string oldHandle, string newHandle,
        MaxioSubscription after, bool prorated, CancellationToken cancellationToken)
    {
        var mapping = await services.Context.UserSubscriptions
            .FirstOrDefaultAsync(s => s.MaxioSubscriptionId == subscriptionId, cancellationToken);
        if (mapping is not null)
        {
            // For a deferred change the current product stays until renewal; reflect the live product handle.
            mapping.ProductHandle = after.Product?.Handle ?? mapping.ProductHandle;
            mapping.State = after.State;
            mapping.UpdatedAt = DateTime.UtcNow;
        }

        var evt = new SubscriptionPlanChangedIntegrationEvent(mapping?.UserId ?? userId, subscriptionId, oldHandle, newHandle, prorated);
        await services.EventService.SaveEventAndSubscriptionsContextChangesAsync(evt);
        await services.EventService.PublishThroughEventBusAsync(evt);
    }

    private static IResult? ValidatePlanChange(MaxioOptions options, PlanChangeRequest request)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.TargetProductHandle))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["targetProductHandle"] = ["A target plan handle is required."]
            });
        }

        if (!IsKnownPlan(options, request.TargetProductHandle))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["targetProductHandle"] = [$"'{request.TargetProductHandle}' is not an available plan."]
            });
        }

        var timing = request.Timing?.Trim().ToLowerInvariant();
        if (timing is not (null or "" or "now" or "renewal"))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["timing"] = ["Timing must be 'now' or 'renewal'."]
            });
        }

        return null;
    }

    private static string NormalizeTiming(string? timing)
        => string.Equals(timing?.Trim(), "renewal", StringComparison.OrdinalIgnoreCase) ? "renewal" : "now";

    private static bool IsKnownPlan(MaxioOptions options, string handle)
        => string.Equals(handle, options.DefaultProductHandle, StringComparison.OrdinalIgnoreCase)
           || string.Equals(handle, options.AlternateProductHandle, StringComparison.OrdinalIgnoreCase);

    private static bool IsLiveState(string state)
        => state is "active" or "trialing" or "assessing" or "on_hold" or "soft_failure" or "past_due";

    private static SubscriptionDto ToDto(MaxioSubscription s) => new(
        s.Id,
        s.Customer?.Id ?? 0,
        s.Product?.Handle ?? string.Empty,
        s.Product?.Name,
        s.State,
        s.ProductPriceInCents,
        s.ProductPriceInCents / 100m,
        s.CurrentBillingAmountInCents,
        s.CancelAtEndOfPeriod,
        s.CurrentPeriodEndsAt,
        s.NextAssessmentAt);

    private static ProblemHttpResult Problem(MaxioApiException ex)
    {
        var detail = ex.Errors.Count > 0 ? string.Join("; ", ex.Errors) : ex.Message;
        var status = ex.StatusCode switch
        {
            null => StatusCodes.Status503ServiceUnavailable,
            System.Net.HttpStatusCode.UnprocessableEntity => StatusCodes.Status422UnprocessableEntity,
            System.Net.HttpStatusCode.NotFound => StatusCodes.Status404NotFound,
            _ => StatusCodes.Status502BadGateway,
        };
        return TypedResults.Problem(detail: detail, statusCode: status, title: "Billing provider request failed");
    }
}
