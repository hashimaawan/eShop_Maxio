namespace eShop.Subscriptions.API.Services;

/// <summary>
/// Verifies the configured component handle resolves to a metered-kind component on the
/// configured product family before any usage is recorded (UC2 precondition). The positive
/// result is cached; on a misconfiguration <see cref="EnsureMeteredAsync"/> throws and no usage
/// is ever sent to the provider.
/// </summary>
public interface IMeteredComponentValidator
{
    Task EnsureMeteredAsync(CancellationToken cancellationToken = default);
}

public sealed class MeteredComponentValidator(IMaxioClient maxio, IOptions<MaxioOptions> options, ILogger<MeteredComponentValidator> logger)
    : IMeteredComponentValidator
{
    private readonly MaxioOptions _options = options.Value;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile bool _validated;

    public async Task EnsureMeteredAsync(CancellationToken cancellationToken = default)
    {
        if (_validated)
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_validated)
            {
                return;
            }

            var component = await maxio.GetFamilyComponentAsync(_options.ProductFamilyId, _options.MeteredComponentId, cancellationToken);

            // Maxio reports metered family components as kind "metered_component" (or "metered").
            var isMetered = component.Kind.Contains("metered", StringComparison.OrdinalIgnoreCase);
            var handleMatches = string.Equals(component.Handle, _options.MeteredComponentHandle, StringComparison.OrdinalIgnoreCase);

            if (!isMetered || !handleMatches)
            {
                throw new InvalidOperationException(
                    $"Configured component '{_options.MeteredComponentHandle}' (id {_options.MeteredComponentId}) " +
                    $"resolved to handle '{component.Handle}' of kind '{component.Kind}' on family {_options.ProductFamilyId}. " +
                    "A metered-kind component is required to record usage.");
            }

            _validated = true;
            logger.LogInformation("Verified metered component '{Handle}' (id {Id}) on family {Family}.",
                component.Handle, component.Id, _options.ProductFamilyId);
        }
        finally
        {
            _gate.Release();
        }
    }
}

/// <summary>Best-effort startup probe of the metered component; logs but never blocks startup.</summary>
public sealed class MeteredComponentStartupCheck(IServiceProvider services, ILogger<MeteredComponentStartupCheck> logger)
    : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = services.CreateScope();
            var validator = scope.ServiceProvider.GetRequiredService<IMeteredComponentValidator>();
            await validator.EnsureMeteredAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            // Don't crash the service if the sandbox is briefly unreachable; usage calls re-validate.
            logger.LogWarning(ex, "Startup metered-component validation did not complete; will retry on first usage call.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
