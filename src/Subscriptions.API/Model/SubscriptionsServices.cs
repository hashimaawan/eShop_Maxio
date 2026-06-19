using Microsoft.AspNetCore.Mvc;

namespace eShop.Subscriptions.API.Model;

/// <summary>
/// Aggregates everything the subscription endpoints depend on, injected as a single
/// <c>[AsParameters]</c> bundle (mirrors Catalog.API's CatalogServices).
/// </summary>
public class SubscriptionsServices(
    SubscriptionsContext context,
    [FromServices] IMaxioClient maxio,
    IOptions<MaxioOptions> options,
    ILogger<SubscriptionsServices> logger,
    [FromServices] ISubscriptionsIntegrationEventService eventService,
    [FromServices] IIdentityService identity)
{
    public SubscriptionsContext Context { get; } = context;
    public IMaxioClient Maxio { get; } = maxio;
    public IOptions<MaxioOptions> Options { get; } = options;
    public ILogger<SubscriptionsServices> Logger { get; } = logger;
    public ISubscriptionsIntegrationEventService EventService { get; } = eventService;
    public IIdentityService Identity { get; } = identity;
}
