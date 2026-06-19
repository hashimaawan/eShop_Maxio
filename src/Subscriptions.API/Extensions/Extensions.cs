using System.Net.Http.Headers;
using System.Text;
using eShop.Subscriptions.API.Services;

public static class Extensions
{
    public static void AddApplicationServices(this IHostApplicationBuilder builder)
    {
        // Typed Maxio options (handles/ids/subdomain from appsettings; ApiKey from user-secrets).
        builder.Services.AddOptions<MaxioOptions>()
            .BindConfiguration("Maxio");

        // Validate eShop JWTs and forwarded user tokens. Registered before the build-time
        // short-circuit so the authorized endpoints' RequireAuthorization metadata resolves
        // during OpenAPI document generation.
        builder.AddDefaultAuthentication();

        // Avoid loading full database config and migrations if startup is being invoked
        // from build-time OpenAPI generation via the GetDocument.Insider tool.
        if (builder.Environment.IsBuild())
        {
            builder.Services.AddDbContext<SubscriptionsContext>();
            return;
        }

        builder.AddNpgsqlDbContext<SubscriptionsContext>("subscriptionsdb");

        // REVIEW: convenient for development; create/seed schema on startup.
        builder.Services.AddMigration<SubscriptionsContext, SubscriptionsContextSeed>();

        // Outbox + integration-event publishing (mirrors Catalog.API).
        builder.Services.AddTransient<IIntegrationEventLogService, IntegrationEventLogService<SubscriptionsContext>>();
        builder.Services.AddTransient<ISubscriptionsIntegrationEventService, SubscriptionsIntegrationEventService>();

        // Publish-only on the shared event bus (no inbound subscriptions for this service).
        builder.AddRabbitMqEventBus("eventbus");

        builder.Services.AddHttpContextAccessor();
        builder.Services.AddTransient<IIdentityService, IdentityService>();

        // Single integration point: a typed HttpClient calling Maxio directly with Basic auth.
        var maxioConfig = builder.Configuration.GetSection("Maxio").Get<MaxioOptions>() ?? new MaxioOptions();
        builder.Services.AddHttpClient<IMaxioClient, MaxioClient>(client =>
        {
            client.BaseAddress = maxioConfig.BuildBaseAddress();
            var basic = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{maxioConfig.ApiKey}:x"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", basic);
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        });

        // UC2 metered-component validation (lazy + best-effort startup probe).
        builder.Services.AddSingleton<IMeteredComponentValidator, MeteredComponentValidator>();
        builder.Services.AddHostedService<MeteredComponentStartupCheck>();
    }
}
