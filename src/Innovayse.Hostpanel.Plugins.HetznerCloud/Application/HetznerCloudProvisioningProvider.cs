using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Results;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Application;

/// <summary>
/// Hetzner Cloud as a Hostpanel virtual server plugin (<see cref="IVirtualServerPlugin"/>, with the
/// server listing of <see cref="IVirtualServerListPlugin"/>). One instance serves every Hetzner Cloud
/// project: each call carries its server record, whose API token is the project token, and the plugin
/// keeps no state between calls. The provisioning reference of a virtual server is its Hetzner id. A
/// create is keyed on the server name the host chose and stored before the first call, so a repeated
/// create finds the server and answers <see cref="PanelOperationOutcome.AlreadyApplied"/>.
/// </summary>
/// <remarks>
/// Hetzner Cloud bills a server by the hour until it is deleted, so a terminate deletes the server for good.
/// Every change that starts an action waits for the action for about ninety seconds and throws when it has
/// not ended, so the host retries. An answer that is not a clear, final refusal (a rate limit, a locked
/// server, a server error) is thrown too. The platform's own sentences are never read, returned or logged.
/// </remarks>
public sealed class HetznerCloudProvisioningProvider : ProvisioningProviderBase, IVirtualServerListPlugin
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "hetzner-cloud";

    /// <summary>The host's transport, the only way the plugin reaches the platform.</summary>
    private readonly IPanelTransport _transport;

    /// <summary>The clock the waits for an action and the usage figures are measured on.</summary>
    private readonly TimeProvider _time;

    /// <summary>Start, stop, reboot, suspend and unsuspend.</summary>
    private readonly HetznerPowerOperations _power;

    /// <summary>Create, terminate, rebuild, change plan and password reset.</summary>
    private readonly HetznerLifecycleOperations _lifecycle;

    /// <summary>Usage, console, catalogues, listing and connection test.</summary>
    private readonly HetznerReadOperations _reads;

    /// <summary>Initializes the provider; called by the plugin activator through its one public constructor.</summary>
    /// <param name="configuration">
    /// The configuration the host composed for this plugin; it holds no server data.
    /// </param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="transport">The host's transport, which creates the client every request is sent on.</param>
    public HetznerCloudProvisioningProvider(
        IConfiguration configuration,
        ILogger<HetznerCloudProvisioningProvider> logger,
        IPanelTransport transport)
        : this(configuration, logger, transport, TimeProvider.System)
    {
    }

    /// <summary>
    /// Test seam: initializes the provider with a clock the test controls. Internal, so the activator never sees it.
    /// </summary>
    /// <param name="configuration">The configuration the host composed for this plugin.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="transport">The host's transport.</param>
    /// <param name="time">The clock the waits and the usage figures are measured on.</param>
    internal HetznerCloudProvisioningProvider(
        IConfiguration configuration,
        ILogger<HetznerCloudProvisioningProvider> logger,
        IPanelTransport transport,
        TimeProvider time)
        : base(PluginId, configuration, logger)
    {
        _transport = transport;
        _time = time;
        _power = new HetznerPowerOperations(logger);
        _lifecycle = new HetznerLifecycleOperations(logger);
        _reads = new HetznerReadOperations(time);
    }

    /// <inheritdoc/>
    public Task<ValueResult<VirtualServerInstance, PanelRefusalReason>> CreateServerAsync(
        VirtualServerCreateContext context,
        CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            Denied<VirtualServerInstance>(),
            api => _lifecycle.CreateAsync(api, context, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> StartServerAsync(PanelAccountContext context, CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            DeniedAction(),
            api => _power.StartAsync(api, context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> StopServerAsync(PanelAccountContext context, CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            DeniedAction(),
            api => _power.StopAsync(api, context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> RebootServerAsync(PanelAccountContext context, CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            DeniedAction(),
            api => _power.RebootAsync(api, context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> SuspendServerAsync(PanelSuspendContext context, CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            DeniedAction(),
            api => _power.SuspendAsync(api, context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> UnsuspendServerAsync(PanelAccountContext context, CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            DeniedAction(),
            api => _power.UnsuspendAsync(api, context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> TerminateServerAsync(PanelTerminateContext context, CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            DeniedAction(),
            api => _lifecycle.TerminateAsync(api, context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<ValueResult<VirtualServerRootPassword, PanelRefusalReason>> RebuildServerAsync(
        VirtualServerRebuildContext context,
        CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            Denied<VirtualServerRootPassword>(),
            api => _lifecycle.RebuildAsync(api, context, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> ChangePlanAsync(PanelChangePackageContext context, CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            DeniedAction(),
            api => _lifecycle.ChangePlanAsync(api, context, ct));
    }

    /// <inheritdoc/>
    public Task<ValueResult<VirtualServerRootPassword, PanelRefusalReason>> ResetRootPasswordAsync(
        PanelChangePasswordContext context,
        CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            Denied<VirtualServerRootPassword>(),
            api => _lifecycle.ResetRootPasswordAsync(api, context, ct));
    }

    /// <inheritdoc/>
    public Task<ValueResult<VirtualServerConsole, PanelRefusalReason>> CreateConsoleSessionAsync(
        PanelAccountContext context,
        CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            Denied<VirtualServerConsole>(),
            api => _reads.ConsoleAsync(api, context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<ValueResult<VirtualServerUsage, PanelRefusalReason>> GetServerUsageAsync(
        PanelAccountContext context,
        CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            Denied<VirtualServerUsage>(),
            api => _reads.UsageAsync(api, context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<ValueResult<IReadOnlyList<VirtualServerImage>, PanelRefusalReason>> ListImagesAsync(
        VirtualServerCatalogContext context,
        CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            Denied<IReadOnlyList<VirtualServerImage>>(),
            api => _reads.ListImagesAsync(api, ct));
    }

    /// <inheritdoc/>
    public Task<ValueResult<IReadOnlyList<VirtualServerPlan>, PanelRefusalReason>> ListPlansAsync(
        VirtualServerCatalogContext context,
        CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            Denied<IReadOnlyList<VirtualServerPlan>>(),
            api => _reads.ListPlansAsync(api, ct));
    }

    /// <inheritdoc/>
    public Task<PanelConnectionTestResult> TestServerConnectionAsync(
        PanelTestConnectionContext context,
        CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            PanelConnectionTestResult.Failed(PanelConnectionOutcome.NotConfigured),
            api => _reads.TestConnectionAsync(api, ct));
    }

    /// <inheritdoc/>
    public Task<PanelAccountListResult> ListServersAsync(PanelListAccountsContext context, CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            PanelAccountListResult.Refused(PanelRefusalReason.AccessDenied),
            api => _reads.ListServersAsync(api, context.Cursor, ct));
    }

    /// <summary>
    /// Builds the answer of an operation that returns no value when the saved server cannot be called.
    /// </summary>
    /// <returns>A refusal with <see cref="PanelRefusalReason.AccessDenied"/>.</returns>
    private static PanelActionResult DeniedAction()
    {
        return PanelActionResult.Refused(PanelRefusalReason.AccessDenied);
    }

    /// <summary>
    /// Builds the answer of an operation that returns a value when the saved server cannot be called.
    /// </summary>
    /// <typeparam name="T">The kind of value the operation answers.</typeparam>
    /// <returns>A refusal with <see cref="PanelRefusalReason.AccessDenied"/>.</returns>
    private static ValueResult<T, PanelRefusalReason> Denied<T>()
        where T : class
    {
        return ValueResult<T, PanelRefusalReason>.Refused(PanelRefusalReason.AccessDenied);
    }

    /// <summary>Runs an operation against the project a saved server points to.</summary>
    /// <typeparam name="TResult">The kind of answer the operation gives.</typeparam>
    /// <param name="server">The server record the host saved.</param>
    /// <param name="unusable">
    /// The answer when the record cannot be called: no token, no
    /// SSL, an unusable host name or port. Nothing is sent then.
    /// </param>
    /// <param name="run">The operation.</param>
    /// <returns>The answer of the operation, or <paramref name="unusable"/>.</returns>
    private Task<TResult> OnProjectAsync<TResult>(
        PanelServerConnection server,
        TResult unusable,
        Func<IHetznerApi, Task<TResult>> run)
    {
        var endpoint = HetznerEndpoint.TryCreate(server);
        if (endpoint is null)
        {
            return Task.FromResult(unusable);
        }

        var api = new HetznerApiClient(_transport.CreateClient(), endpoint, _time, Logger);
        return run(api);
    }
}
