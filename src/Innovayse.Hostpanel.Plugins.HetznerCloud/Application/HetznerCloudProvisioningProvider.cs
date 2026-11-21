using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Results;
using Hostpanel.Sdk.Plugins.Store;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Application;

/// <summary>
/// Hetzner Cloud as a Hostpanel virtual server plugin (<see cref="IVirtualServerPlugin"/>, with the server listing of
/// <see cref="IVirtualServerListPlugin"/> and the snapshots of <see cref="IVirtualServerSnapshotPlugin"/>). One
/// instance serves every Hetzner Cloud project: each call carries its
/// server record, whose API token is the project token, and the plugin keeps no state in memory between calls; what
/// it must remember about a service (suspended, a plan change under way) is in its own store. The provisioning
/// reference of a virtual server is its Hetzner id. A create is keyed on the server name the host chose and stored
/// before the first call, so a repeated create finds the server and answers
/// <see cref="PanelOperationOutcome.AlreadyApplied"/>.
/// </summary>
/// <remarks>
/// Hetzner Cloud bills a server by the hour until it is deleted, so a terminate deletes the server for good. Every
/// change that starts an action waits for the action, pausing up to ninety seconds in all plus the time the reads take,
/// and throws when the action has not ended, so the host retries. An answer that is not a clear, final refusal (a rate
/// limit, a locked server, a server error) is thrown too. The platform's own sentences are never read, returned or
/// logged. The plugin talks to the Hetzner Cloud API host only; a saved server that names another host or port is not
/// called.
/// </remarks>
public sealed class HetznerCloudProvisioningProvider
    : ProvisioningProviderBase, IVirtualServerListPlugin, IVirtualServerSnapshotPlugin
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

    /// <summary>List, create, restore and delete of snapshots.</summary>
    private readonly HetznerSnapshotOperations _snapshots;

    /// <summary>Initializes the provider; called by the plugin activator through its one public constructor.</summary>
    /// <param name="configuration">
    /// The configuration the host composed for this plugin; it holds no server data.
    /// </param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="transport">The host's transport, which creates the client every request is sent on.</param>
    /// <param name="store">
    /// The plugin's own store, where the suspension of a service and a plan change in progress are kept.
    /// </param>
    public HetznerCloudProvisioningProvider(
        IConfiguration configuration,
        ILogger<HetznerCloudProvisioningProvider> logger,
        IPanelTransport transport,
        IPluginStore store)
        : this(configuration, logger, transport, store, TimeProvider.System)
    {
    }

    /// <summary>
    /// Test seam: initializes the provider with a clock the test controls. Internal, so the activator never sees it.
    /// </summary>
    /// <param name="configuration">The configuration the host composed for this plugin.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="transport">The host's transport.</param>
    /// <param name="store">The plugin's own store.</param>
    /// <param name="time">The clock the waits and the usage figures are measured on.</param>
    internal HetznerCloudProvisioningProvider(
        IConfiguration configuration,
        ILogger<HetznerCloudProvisioningProvider> logger,
        IPanelTransport transport,
        IPluginStore store,
        TimeProvider time)
        : base(PluginId, configuration, logger)
    {
        _transport = transport;
        _time = time;
        var state = new HetznerServiceState(store);
        _power = new HetznerPowerOperations(logger, state);
        _lifecycle = new HetznerLifecycleOperations(logger, state);
        _reads = new HetznerReadOperations(time, state);
        _snapshots = new HetznerSnapshotOperations(logger, state);
    }

    /// <inheritdoc/>
    public Task<ValueResult<VirtualServerInstance, PanelRefusalReason>> CreateServerAsync(
        VirtualServerCreateContext context,
        CancellationToken ct)
    {
        var settings = ReadSettings()?.WithOptions(context.ProductOptions);
        return OnProjectAsync(
            context.Server,
            HetznerServerAccess.AccessDenied<VirtualServerInstance>(),
            api => _lifecycle.CreateAsync(api, context, settings, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> StartServerAsync(PanelAccountContext context, CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            HetznerServerAccess.AccessDenied(),
            api => _power.StartAsync(api, context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> StopServerAsync(PanelAccountContext context, CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            HetznerServerAccess.AccessDenied(),
            api => _power.StopAsync(api, context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> RebootServerAsync(PanelAccountContext context, CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            HetznerServerAccess.AccessDenied(),
            api => _power.RebootAsync(api, context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> SuspendServerAsync(PanelSuspendContext context, CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            HetznerServerAccess.AccessDenied(),
            api => _power.SuspendAsync(api, context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> UnsuspendServerAsync(PanelAccountContext context, CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            HetznerServerAccess.AccessDenied(),
            api => _power.UnsuspendAsync(api, context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> TerminateServerAsync(PanelTerminateContext context, CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            HetznerServerAccess.AccessDenied(),
            api => _lifecycle.TerminateAsync(api, context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<ValueResult<VirtualServerRootPassword, PanelRefusalReason>> RebuildServerAsync(
        VirtualServerRebuildContext context,
        CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            HetznerServerAccess.AccessDenied<VirtualServerRootPassword>(),
            api => _lifecycle.RebuildAsync(api, context, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> ChangePlanAsync(PanelChangePackageContext context, CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            HetznerServerAccess.AccessDenied(),
            api => _lifecycle.ChangePlanAsync(api, context, ct));
    }

    /// <inheritdoc/>
    public Task<ValueResult<VirtualServerRootPassword, PanelRefusalReason>> ResetRootPasswordAsync(
        PanelChangePasswordContext context,
        CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            HetznerServerAccess.AccessDenied<VirtualServerRootPassword>(),
            api => _lifecycle.ResetRootPasswordAsync(api, context, ct));
    }

    /// <inheritdoc/>
    public Task<ValueResult<VirtualServerConsole, PanelRefusalReason>> CreateConsoleSessionAsync(
        PanelAccountContext context,
        CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            HetznerServerAccess.AccessDenied<VirtualServerConsole>(),
            api => _reads.ConsoleAsync(api, context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<ValueResult<VirtualServerUsage, PanelRefusalReason>> GetServerUsageAsync(
        PanelAccountContext context,
        CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            HetznerServerAccess.AccessDenied<VirtualServerUsage>(),
            api => _reads.UsageAsync(api, context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<ValueResult<IReadOnlyList<VirtualServerImage>, PanelRefusalReason>> ListImagesAsync(
        VirtualServerCatalogContext context,
        CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            HetznerServerAccess.AccessDenied<IReadOnlyList<VirtualServerImage>>(),
            api => _reads.ListImagesAsync(api, ct));
    }

    /// <inheritdoc/>
    public Task<ValueResult<IReadOnlyList<VirtualServerPlan>, PanelRefusalReason>> ListPlansAsync(
        VirtualServerCatalogContext context,
        CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            HetznerServerAccess.AccessDenied<IReadOnlyList<VirtualServerPlan>>(),
            api => _reads.ListPlansAsync(api, ReadSettings()?.Location, ct));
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
            PanelAccountListResult.Refused(HetznerServerAccess.ToRefusal(HetznerFailure.AccessDenied)),
            api => _reads.ListServersAsync(api, context.Cursor, ct));
    }

    /// <inheritdoc/>
    public Task<ValueResult<IReadOnlyList<VirtualServerRestorePoint>, PanelRefusalReason>> ListSnapshotsAsync(
        PanelAccountContext context,
        CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            HetznerServerAccess.AccessDenied<IReadOnlyList<VirtualServerRestorePoint>>(),
            api => _snapshots.ListAsync(api, context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> CreateSnapshotAsync(
        VirtualServerRestorePointCreateContext context,
        CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            HetznerServerAccess.AccessDenied(),
            api => _snapshots.CreateAsync(api, context, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> RestoreSnapshotAsync(VirtualServerRestorePointContext context, CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            HetznerServerAccess.AccessDenied(),
            api => _snapshots.RestoreAsync(api, context, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> DeleteSnapshotAsync(VirtualServerRestorePointContext context, CancellationToken ct)
    {
        return OnProjectAsync(
            context.Server,
            HetznerServerAccess.AccessDenied(),
            api => _snapshots.DeleteAsync(api, context, ct));
    }

    /// <summary>Reads the settings the operator saved for the plugin.</summary>
    /// <returns>The settings, or <see langword="null"/> when one of them cannot be understood.</returns>
    private HetznerSettings? ReadSettings()
    {
        return HetznerSettings.Read(
            GetConfig(HetznerConfigKeys.Location),
            GetConfig(HetznerConfigKeys.FirewallId),
            GetConfig(HetznerConfigKeys.NetworkId));
    }

    /// <summary>Runs an operation against the project a saved server points to.</summary>
    /// <typeparam name="TResult">The kind of answer the operation gives.</typeparam>
    /// <param name="server">The server record the host saved.</param>
    /// <param name="unusable">
    /// The answer when the record cannot be called: no token, no SSL, or a host name or port that is not the Hetzner
    /// Cloud API's. Nothing is sent then.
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
