using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Results;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Application;

/// <summary>
/// Create, terminate, rebuild, change plan and reset the root password. A create is keyed on the server name: a server
/// that already holds the name and carries the label of the same service is the earlier attempt and is answered
/// <c>AlreadyApplied</c> once it has settled; a server of another service, or one with no label, holds the name and the
/// create is refused. A terminate really deletes the server, because Hetzner Cloud bills it by the hour until it is
/// gone, and a server is only treated as gone when the platform itself answers that it does not exist. A plan change
/// writes a resume marker in the plugin's own store before it powers the server off and removes it after the server is
/// back as it was, so a retry of an interrupted change finishes it.
/// </summary>
internal sealed class HetznerLifecycleOperations
{
    /// <summary>Structured logger; it receives only service ids.</summary>
    private readonly ILogger _logger;

    /// <summary>Where the suspension of a service and the resume marker of a plan change are kept.</summary>
    private readonly IHetznerServiceState _state;

    /// <summary>Initializes the operations.</summary>
    /// <param name="logger">Structured logger.</param>
    /// <param name="state">Where the state of a service is kept.</param>
    public HetznerLifecycleOperations(ILogger logger, IHetznerServiceState state)
    {
        _logger = logger;
        _state = state;
    }

    /// <summary>Creates a server, or finds the one an earlier attempt created.</summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="context">The create.</param>
    /// <param name="settings">
    /// The settings of the plugin, or <see langword="null"/> when a setting cannot be understood.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The server, or a refusal. The root password the platform generated is returned only by the call that created the
    /// server.
    /// </returns>
    /// <exception cref="HetznerApiException">
    /// The earlier attempt is still being created, or the backup the product asks for could not be switched on, so the
    /// host retries.
    /// </exception>
    public async Task<ValueResult<VirtualServerInstance, PanelRefusalReason>> CreateAsync(
        IHetznerApi api,
        VirtualServerCreateContext context,
        HetznerSettings? settings,
        CancellationToken ct)
    {
        if (settings is null)
        {
            return Refused(PanelRefusalReason.Other);
        }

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
            return await EarlierAttemptAsync(api, existing.Value, context.Service.ServiceId, settings, ct);
        }

        if (lookup != HetznerFailure.NotFound)
        {
            return Refused(HetznerServerAccess.ToRefusal(lookup));
        }

        var plan = await api.FindPlanAsync(context.Plan.Name, settings.Location, ct);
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
            context.SshPublicKey,
            settings);
        var created = await api.CreateServerAsync(newServer, ct);
        if (created.Failure is { } failure)
        {
            return await RefusedCreateAsync(api, context, settings, failure, ct);
        }

        _logger.LogInformation("Hetzner Cloud server created for service {ServiceId}.", context.Service.ServiceId);
        var server = created.Value.Server;
        await EnsureBackupsAsync(api, server, settings, ct);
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
            if (failure != HetznerFailure.NotFound)
            {
                return PanelActionResult.Refused(HetznerServerAccess.ToRefusal(failure));
            }

            await _state.ClearAsync(service.ServiceId, ct);
            return PanelActionResult.AlreadyDone();
        }

        await _state.ClearAsync(service.ServiceId, ct);
        _logger.LogInformation("Hetzner Cloud server of service {ServiceId} deleted.", service.ServiceId);
        return PanelActionResult.Done();
    }

    /// <summary>Reinstalls a server from an image, erasing its disk.</summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="context">The server and the image.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The root password the platform generated, or a refusal.</returns>
    /// <exception cref="HetznerApiException">The server is changing state, so the host retries.</exception>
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
        if (await _state.IsSuspendedAsync(context.Service.ServiceId, ct))
        {
            return HetznerServerAccess.AccessDenied<VirtualServerRootPassword>();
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
    /// Moves a server to another plan. The resume marker is written first, recording whether the server runs; the
    /// server is then powered off, moved with its disk upgraded to the size of the new plan, powered on again if it was
    /// running, and the marker is removed. A server that was off stays off. A retry of an interrupted change reads the
    /// marker and finishes the job. If the platform refuses the move after the power off, the server is powered on
    /// again when it was running, the marker is removed and the refusal is the answer. A plan with a smaller disk than
    /// the server has now is refused, because the platform cannot shrink a disk.
    /// </summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="context">The server and the plan.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>AlreadyApplied</c> for a server already on the plan with no change under way, <c>PackageUnknown</c> for a
    /// plan that cannot be ordered, otherwise the outcome of the move.
    /// </returns>
    /// <exception cref="HetznerApiException">The server is changing state, so the host retries.</exception>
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
        if (await _state.IsSuspendedAsync(context.Service.ServiceId, ct))
        {
            return HetznerServerAccess.AccessDenied();
        }

        var mark = await _state.PlanChangeOfAsync(context.Service.ServiceId, ct);
        if (server.PlanName == context.Package.Name)
        {
            return mark == HetznerPlanChangeMark.None
                ? PanelActionResult.AlreadyDone()
                : await ResumePlanChangeAsync(api, server, mark, context.Service, ct);
        }

        var plan = await api.FindPlanAsync(context.Package.Name, null, ct);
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
        if (mark == HetznerPlanChangeMark.None)
        {
            mark = server.Status == HetznerServerStatus.Running
                ? HetznerPlanChangeMark.WasRunning
                : HetznerPlanChangeMark.WasOff;
            await _state.SetPlanChangeAsync(context.Service.ServiceId, mark, ct);
        }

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
            return await RefusedMoveAsync(api, server, context.Service, mark, notMoved, ct);
        }

        var startServer = mark == HetznerPlanChangeMark.WasRunning;
        return await FinishPlanChangeAsync(api, server, startServer, context.Service, ct);
    }

    /// <summary>
    /// Resets the root password of a running server. Hetzner Cloud cannot set a chosen password, so the password the
    /// host sent is not used: the platform generates one and the plugin answers it.
    /// </summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="context">The server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The generated password, <c>AccessDenied</c> for a suspended server, <c>Other</c> for a server that is off, or
    /// the platform's refusal.
    /// </returns>
    /// <exception cref="HetznerApiException">The server is changing state, so the host retries.</exception>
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
        if (await _state.IsSuspendedAsync(context.Service.ServiceId, ct))
        {
            return HetznerServerAccess.AccessDenied<VirtualServerRootPassword>();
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
    /// Answers a create that found a server under its name: the earlier attempt of the same service, or a stranger's
    /// server. The earlier attempt is answered only once it has settled, because a server that is still being created
    /// has no address yet and its create may still fail. The backup the product asks for is switched on here as well
    /// when the earlier attempt was cut off before it did, so a repeat ends in the same state as the first call.
    /// </summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="server">The server that holds the name.</param>
    /// <param name="serviceId">The host's id of the service that asks.</param>
    /// <param name="settings">What the server is to be created with.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>AlreadyApplied</c> with the server's reference for the same service, otherwise <c>NameInvalid</c>. The root
    /// password is never available again, so it is not part of the answer and the instance says it is lost
    /// (<see cref="VirtualServerInstance.PasswordUnknown"/>), which makes the host offer a root password reset.
    /// </returns>
    /// <exception cref="HetznerApiException">
    /// The earlier attempt is still being created, or the backup the product asks for could not be switched on.
    /// </exception>
    private static async Task<ValueResult<VirtualServerInstance, PanelRefusalReason>> EarlierAttemptAsync(
        IHetznerApi api,
        HetznerServer server,
        int serviceId,
        HetznerSettings settings,
        CancellationToken ct)
    {
        if (!HetznerLabels.IsOwnedBy(server.Labels, serviceId))
        {
            return Refused(PanelRefusalReason.NameInvalid);
        }

        HetznerServerAccess.RequireSettled(server);
        await EnsureBackupsAsync(api, server, settings, ct);
        var instance = new VirtualServerInstance(server.Reference, server.Ipv4Address, server.Ipv6Address, null)
        {
            PasswordUnknown = true,
        };
        return ValueResult<VirtualServerInstance, PanelRefusalReason>.AlreadyDone(instance);
    }

    /// <summary>Gives the refusal reason for a failed lookup of the plan or the image a create names.</summary>
    /// <param name="failure">Why the lookup failed.</param>
    /// <param name="unknown">The reason when the platform holds no such plan or image.</param>
    /// <returns>The reason.</returns>
    private static PanelRefusalReason ReasonForLookup(HetznerFailure failure, PanelRefusalReason unknown)
    {
        return failure == HetznerFailure.NotFound ? unknown : HetznerServerAccess.ToRefusal(failure);
    }

    /// <summary>
    /// Answers a create the platform refused. A refused name may be a concurrent attempt of the same service that won,
    /// so the name is looked up again before it is called taken.
    /// </summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="context">The create.</param>
    /// <param name="settings">What the server is to be created with.</param>
    /// <param name="failure">Why the platform refused.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The earlier attempt, or the refusal.</returns>
    /// <exception cref="HetznerApiException">
    /// The earlier attempt is still being created, or the backup the product asks for could not be switched on.
    /// </exception>
    private static async Task<ValueResult<VirtualServerInstance, PanelRefusalReason>> RefusedCreateAsync(
        IHetznerApi api,
        VirtualServerCreateContext context,
        HetznerSettings settings,
        HetznerFailure failure,
        CancellationToken ct)
    {
        if (failure != HetznerFailure.NameTaken)
        {
            return Refused(HetznerServerAccess.ToRefusal(failure));
        }

        var after = await api.FindServerByNameAsync(context.Name, ct);
        if (after.Failure is not null)
        {
            return Refused(PanelRefusalReason.NameInvalid);
        }

        return await EarlierAttemptAsync(api, after.Value, context.Service.ServiceId, settings, ct);
    }

    /// <summary>
    /// Switches the automatic backup on for a server whose product asks for it and that has none yet. The platform's
    /// create call has no member for it, so it is a call of its own after the server exists. A refusal is never a
    /// final answer of the create, because that would leave a billed server with no service: it throws the exception
    /// of an unfinished operation, so the host repeats the create, which finds the server of this service and tries
    /// the backup again, and the root password is then reported as lost.
    /// </summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="server">The server, as it was read or created.</param>
    /// <param name="settings">What the server is to be created with.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that ends when the backup is on or was not asked for.</returns>
    /// <exception cref="HetznerApiException">
    /// The platform refused the backup or answered something that leaves the outcome unknown.
    /// </exception>
    private static async Task EnsureBackupsAsync(
        IHetznerApi api,
        HetznerServer server,
        HetznerSettings settings,
        CancellationToken ct)
    {
        if (!settings.Backups || server.BackupsEnabled)
        {
            return;
        }

        var enabled = await api.EnableBackupAsync(server.Id, ct);
        if (enabled.Failure is not null)
        {
            throw new HetznerApiException(HetznerApiProblem.ActionFailed, "the backup could not be switched on");
        }
    }

    /// <summary>
    /// Answers a plan change the platform refused after the server was powered off. A clean refusal is final, so the
    /// retry would meet the same refusal and the server must not be left off: it is powered on again when the marker
    /// says it ran before the change, and the marker is removed. If powering it on is itself refused, the marker stays
    /// and that refusal is the answer, so a retry can still put the server back.
    /// </summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="server">The server, as it was read before the change.</param>
    /// <param name="service">The service the marker belongs to.</param>
    /// <param name="mark">What the marker says about the state the server was in before the change.</param>
    /// <param name="refusal">Why the platform refused the move.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The refusal of the move, or the refusal of putting the server back.</returns>
    /// <exception cref="HetznerApiException">
    /// The platform answered something that leaves the outcome unknown.
    /// </exception>
    private async Task<PanelActionResult> RefusedMoveAsync(
        IHetznerApi api,
        HetznerServer server,
        PanelService service,
        HetznerPlanChangeMark mark,
        HetznerFailure refusal,
        CancellationToken ct)
    {
        if (mark == HetznerPlanChangeMark.WasRunning)
        {
            var started = await api.PowerOnAsync(server.Id, ct);
            if (started.Failure is { } notStarted)
            {
                return HetznerServerAccess.ActionFor(notStarted);
            }
        }

        await _state.SetPlanChangeAsync(service.ServiceId, HetznerPlanChangeMark.None, ct);
        return HetznerServerAccess.ActionFor(refusal);
    }

    /// <summary>
    /// Finishes a plan change whose server is already on the new plan: the earlier attempt moved it and was interrupted
    /// before it powered the server on or removed the marker.
    /// </summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="server">The server, on the new plan and carrying the marker.</param>
    /// <param name="mark">What the marker says about the state the server was in before the change.</param>
    /// <param name="service">The service, for the log line.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome of the power on, if one is due, and of removing the marker.</returns>
    /// <exception cref="HetznerApiException">The server is changing state, so the host retries.</exception>
    private async Task<PanelActionResult> ResumePlanChangeAsync(
        IHetznerApi api,
        HetznerServer server,
        HetznerPlanChangeMark mark,
        PanelService service,
        CancellationToken ct)
    {
        HetznerServerAccess.RequireSettled(server);
        var startServer = mark == HetznerPlanChangeMark.WasRunning && server.Status == HetznerServerStatus.Off;
        return await FinishPlanChangeAsync(api, server, startServer, service, ct);
    }

    /// <summary>Ends a plan change: powers the server on when it ran before, then removes the marker.</summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="server">The server, as it was read before the change.</param>
    /// <param name="startServer">
    /// Whether the server is to be powered on: it ran before the change and is off now.
    /// </param>
    /// <param name="service">The service, for the log line.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome of the power on, if one is due, and of removing the marker.</returns>
    private async Task<PanelActionResult> FinishPlanChangeAsync(
        IHetznerApi api,
        HetznerServer server,
        bool startServer,
        PanelService service,
        CancellationToken ct)
    {
        if (startServer)
        {
            var started = await api.PowerOnAsync(server.Id, ct);
            if (started.Failure is { } notStarted)
            {
                return HetznerServerAccess.ActionFor(notStarted);
            }
        }

        await _state.SetPlanChangeAsync(service.ServiceId, HetznerPlanChangeMark.None, ct);
        _logger.LogInformation("Hetzner Cloud server of service {ServiceId} moved to another plan.", service.ServiceId);
        return PanelActionResult.Done();
    }
}
