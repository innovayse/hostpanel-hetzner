using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Results;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Application;

/// <summary>
/// Create, terminate, rebuild, change plan and reset the root password. A create is keyed on the server name: a
/// server that already holds the name and carries the label of the same service is the earlier attempt and is
/// answered <c>AlreadyApplied</c>; a server of another service, or one with no label, holds the name and the
/// create is refused. A terminate really deletes the server, because Hetzner Cloud bills it by the hour until
/// it is gone, and a server is only treated as gone when the platform itself answers that it does not exist.
/// </summary>
internal sealed class HetznerLifecycleOperations
{
    /// <summary>Structured logger; it receives only service ids.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the operations.</summary>
    /// <param name="logger">Structured logger.</param>
    public HetznerLifecycleOperations(ILogger logger)
    {
        _logger = logger;
    }

    /// <summary>Creates a server, or finds the one an earlier attempt created.</summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="context">The create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The server, or a refusal. The root password the platform
    /// generated is returned only by the call that created the server.
    /// </returns>
    public async Task<ValueResult<VirtualServerInstance, PanelRefusalReason>> CreateAsync(
        IHetznerApi api,
        VirtualServerCreateContext context,
        CancellationToken ct)
    {
        if (!HetznerNames.IsValid(context.Name))
        {
            return Refused(PanelRefusalReason.NameInvalid);
        }

        if (string.IsNullOrWhiteSpace(context.Plan.Name))
        {
            return Refused(PanelRefusalReason.PackageUnknown);
        }

        if (string.IsNullOrWhiteSpace(context.ImageId))
        {
            return Refused(PanelRefusalReason.ImageUnknown);
        }

        if (context.SshPublicKey is { } key && !HetznerUserData.IsValidKey(key))
        {
            return Refused(PanelRefusalReason.Other);
        }

        var existing = await api.FindServerByNameAsync(context.Name, ct);
        if (existing.Failure is not { } lookup)
        {
            return EarlierAttempt(existing.Value, context.Service.ServiceId);
        }

        if (lookup != HetznerFailure.NotFound)
        {
            return Refused(HetznerErrors.ToRefusal(lookup));
        }

        var plan = await api.FindPlanAsync(context.Plan.Name, ct);
        if (plan.Failure is { } planFailure)
        {
            return Refused(ReasonForLookup(planFailure, PanelRefusalReason.PackageUnknown));
        }

        var image = await api.FindImageAsync(context.ImageId, ct);
        if (image.Failure is { } imageFailure)
        {
            return Refused(ReasonForLookup(imageFailure, PanelRefusalReason.ImageUnknown));
        }

        var newServer = new HetznerNewServer(
            context.Name,
            context.Plan.Name,
            context.ImageId,
            context.Service.ServiceId,
            context.SshPublicKey);
        var created = await api.CreateServerAsync(newServer, ct);
        if (created.Failure is { } failure)
        {
            return await RefusedCreateAsync(api, context, failure, ct);
        }

        _logger.LogInformation("Hetzner Cloud server created for service {ServiceId}.", context.Service.ServiceId);
        var server = created.Value.Server;
        var instance = new VirtualServerInstance(
            server.Reference,
            server.Ipv4Address,
            server.Ipv6Address,
            created.Value.RootPassword.Value);
        return ValueResult<VirtualServerInstance, PanelRefusalReason>.Done(instance);
    }

    /// <summary>Deletes a server for good.</summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="service">The service and its server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c> when the server was deleted now, <c>AlreadyApplied</c> when the platform holds no such server
    /// (or the host never got a reference), <c>Refused</c> when the platform refused and the server is still there.
    /// </returns>
    public async Task<PanelActionResult> TerminateAsync(IHetznerApi api, PanelService service, CancellationToken ct)
    {
        if (!HetznerReferences.TryParse(service.ProvisioningRef, out var id))
        {
            return PanelActionResult.AlreadyDone();
        }

        var deleted = await api.DeleteServerAsync(id, ct);
        if (deleted.Failure is { } failure)
        {
            return failure == HetznerFailure.NotFound
                ? PanelActionResult.AlreadyDone()
                : PanelActionResult.Refused(HetznerErrors.ToRefusal(failure));
        }

        _logger.LogInformation("Hetzner Cloud server of service {ServiceId} deleted.", service.ServiceId);
        return PanelActionResult.Done();
    }

    /// <summary>Reinstalls a server from an image, erasing its disk.</summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="context">The server and the image.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The root password the platform generated, or a refusal.</returns>
    public async Task<ValueResult<VirtualServerRootPassword, PanelRefusalReason>> RebuildAsync(
        IHetznerApi api,
        VirtualServerRebuildContext context,
        CancellationToken ct)
    {
        var loaded = await HetznerServerAccess.LoadAsync(api, context.Service, ct);
        if (loaded.Failure is { } missing)
        {
            return HetznerServerAccess.ValueFor<VirtualServerRootPassword>(missing);
        }

        var server = loaded.Value;
        if (server.IsSuspended)
        {
            return HetznerServerAccess.Suspended<VirtualServerRootPassword>();
        }

        HetznerServerAccess.RequireSettled(server);
        var image = await api.FindImageAsync(context.ImageId, ct);
        if (image.Failure is { } imageFailure)
        {
            return imageFailure == HetznerFailure.NotFound
                ? ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Refused(PanelRefusalReason.ImageUnknown)
                : HetznerServerAccess.ValueFor<VirtualServerRootPassword>(imageFailure);
        }

        var rebuilt = await api.RebuildAsync(server.Id, context.ImageId, ct);
        if (rebuilt.Failure is { } failure)
        {
            return HetznerServerAccess.ValueFor<VirtualServerRootPassword>(failure);
        }

        _logger.LogInformation("Hetzner Cloud server of service {ServiceId} rebuilt.", context.Service.ServiceId);
        var password = new VirtualServerRootPassword(rebuilt.Value.Value);
        return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Done(password);
    }

    /// <summary>
    /// Moves a server to another plan. The server is powered off, moved with its disk upgraded to
    /// the size of the new plan, and powered on again, so it ends running; a plan with a smaller
    /// disk than the server has now is refused, because the platform cannot shrink a disk.
    /// </summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="context">The server and the plan.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>AlreadyApplied</c> for a server already on the plan, <c>PackageUnknown</c>
    /// for a plan that cannot be ordered, otherwise the outcome of the move.
    /// </returns>
    public async Task<PanelActionResult> ChangePlanAsync(
        IHetznerApi api,
        PanelChangePackageContext context,
        CancellationToken ct)
    {
        var loaded = await HetznerServerAccess.LoadAsync(api, context.Service, ct);
        if (loaded.Failure is { } missing)
        {
            return HetznerServerAccess.ActionFor(missing);
        }

        var server = loaded.Value;
        if (server.IsSuspended)
        {
            return PanelActionResult.Refused(PanelRefusalReason.AccessDenied);
        }

        if (server.PlanName == context.Package.Name)
        {
            return PanelActionResult.AlreadyDone();
        }

        var plan = await api.FindPlanAsync(context.Package.Name, ct);
        if (plan.Failure is { } planFailure)
        {
            return planFailure == HetznerFailure.NotFound
                ? PanelActionResult.Refused(PanelRefusalReason.PackageUnknown)
                : HetznerServerAccess.ActionFor(planFailure);
        }

        if (plan.Value.DiskBytes is { } targetDisk && server.DiskBytes is { } currentDisk && targetDisk < currentDisk)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        HetznerServerAccess.RequireSettled(server);
        if (server.Status == HetznerServerStatus.Running)
        {
            var stopped = await api.PowerOffAsync(server.Id, ct);
            if (stopped.Failure is { } notStopped)
            {
                return HetznerServerAccess.ActionFor(notStopped);
            }
        }

        var moved = await api.ChangePlanAsync(server.Id, context.Package.Name, ct);
        if (moved.Failure is { } notMoved)
        {
            return HetznerServerAccess.ActionFor(notMoved);
        }

        var started = await api.PowerOnAsync(server.Id, ct);
        if (started.Failure is null)
        {
            _logger.LogInformation(
                "Hetzner Cloud server of service {ServiceId} moved to another plan.",
                context.Service.ServiceId);
        }

        return HetznerServerAccess.ActionFor(started, PanelActionResult.Done());
    }

    /// <summary>
    /// Resets the root password of a running server. Hetzner Cloud cannot set a chosen password, so
    /// the password the host sent is not used: the platform generates one and the plugin answers it.
    /// </summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="context">The server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The generated password, <c>AccessDenied</c> for a suspended server,
    /// <c>Other</c> for a server that is off, or the platform's refusal.
    /// </returns>
    public async Task<ValueResult<VirtualServerRootPassword, PanelRefusalReason>> ResetRootPasswordAsync(
        IHetznerApi api,
        PanelChangePasswordContext context,
        CancellationToken ct)
    {
        var loaded = await HetznerServerAccess.LoadAsync(api, context.Service, ct);
        if (loaded.Failure is { } missing)
        {
            return HetznerServerAccess.ValueFor<VirtualServerRootPassword>(missing);
        }

        var server = loaded.Value;
        if (server.IsSuspended)
        {
            return HetznerServerAccess.Suspended<VirtualServerRootPassword>();
        }

        HetznerServerAccess.RequireSettled(server);
        if (server.Status == HetznerServerStatus.Off)
        {
            return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Refused(PanelRefusalReason.Other);
        }

        var reset = await api.ResetPasswordAsync(server.Id, ct);
        if (reset.Failure is { } failure)
        {
            return HetznerServerAccess.ValueFor<VirtualServerRootPassword>(failure);
        }

        _logger.LogInformation("Hetzner Cloud root password of service {ServiceId} reset.", context.Service.ServiceId);
        var password = new VirtualServerRootPassword(reset.Value.Value);
        return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Done(password);
    }

    /// <summary>Builds a refused create.</summary>
    /// <param name="reason">Why.</param>
    /// <returns>The refusal.</returns>
    private static ValueResult<VirtualServerInstance, PanelRefusalReason> Refused(PanelRefusalReason reason)
    {
        return ValueResult<VirtualServerInstance, PanelRefusalReason>.Refused(reason);
    }

    /// <summary>
    /// Answers a create that found a server under its name: the
    /// earlier attempt of the same service, or a stranger's server.
    /// </summary>
    /// <param name="server">The server that holds the name.</param>
    /// <param name="serviceId">The host's id of the service that asks.</param>
    /// <returns>
    /// <c>AlreadyApplied</c> with the server's reference for the same service, otherwise
    /// <c>NameInvalid</c>. The root password is never available again, so it is not part of the answer.
    /// </returns>
    private static ValueResult<VirtualServerInstance, PanelRefusalReason> EarlierAttempt(
        HetznerServer server,
        int serviceId)
    {
        if (!HetznerLabels.IsOwnedBy(server.Labels, serviceId))
        {
            return Refused(PanelRefusalReason.NameInvalid);
        }

        var instance = new VirtualServerInstance(server.Reference, server.Ipv4Address, server.Ipv6Address, null);
        return ValueResult<VirtualServerInstance, PanelRefusalReason>.AlreadyDone(instance);
    }

    /// <summary>Gives the refusal reason for a failed lookup of the plan or the image a create names.</summary>
    /// <param name="failure">Why the lookup failed.</param>
    /// <param name="unknown">The reason when the platform holds no such plan or image.</param>
    /// <returns>The reason.</returns>
    private static PanelRefusalReason ReasonForLookup(HetznerFailure failure, PanelRefusalReason unknown)
    {
        return failure == HetznerFailure.NotFound ? unknown : HetznerErrors.ToRefusal(failure);
    }

    /// <summary>
    /// Answers a create the platform refused. A refused name may be a concurrent attempt of
    /// the same service that won, so the name is looked up again before it is called taken.
    /// </summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="context">The create.</param>
    /// <param name="failure">Why the platform refused.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The earlier attempt, or the refusal.</returns>
    private static async Task<ValueResult<VirtualServerInstance, PanelRefusalReason>> RefusedCreateAsync(
        IHetznerApi api,
        VirtualServerCreateContext context,
        HetznerFailure failure,
        CancellationToken ct)
    {
        if (failure != HetznerFailure.NameTaken)
        {
            return Refused(HetznerErrors.ToRefusal(failure));
        }

        var after = await api.FindServerByNameAsync(context.Name, ct);
        if (after.Failure is not null)
        {
            return Refused(PanelRefusalReason.NameInvalid);
        }

        return EarlierAttempt(after.Value, context.Service.ServiceId);
    }
}
