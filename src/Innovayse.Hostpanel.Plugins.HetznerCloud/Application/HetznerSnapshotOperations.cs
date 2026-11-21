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
/// The snapshots of a server. A snapshot is an image that carries the label of the service, so the plugin keeps no
/// record of its own: the list of the images with the label is the list of the snapshots of the service, the
/// description of an image is the name the host chose, and a repeated request finds the snapshot it made earlier by
/// that name. A snapshot that is still being made is answered <c>Pending</c>. Only an image of the service is ever
/// restored or deleted, so an id of a foreign image changes nothing. Hetzner Cloud keeps a snapshot after its server
/// is deleted and bills it by the gigabyte until it is deleted.
/// </summary>
internal sealed class HetznerSnapshotOperations
{
    /// <summary>Structured logger; it receives only service ids.</summary>
    private readonly ILogger _logger;

    /// <summary>Tells whether the host suspended a service.</summary>
    private readonly IHetznerServiceState _state;

    /// <summary>Initializes the operations.</summary>
    /// <param name="logger">Structured logger.</param>
    /// <param name="state">Where the state of a service is kept.</param>
    public HetznerSnapshotOperations(ILogger logger, IHetznerServiceState state)
    {
        _logger = logger;
        _state = state;
    }

    /// <summary>Lists the snapshots of a service.</summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="service">The service and its server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The snapshots, <c>NotFound</c> for a server the project does not hold, or a refusal.</returns>
    public async Task<ValueResult<IReadOnlyList<VirtualServerRestorePoint>, PanelRefusalReason>> ListAsync(
        IHetznerApi api,
        PanelService service,
        CancellationToken ct)
    {
        var loaded = await HetznerServerAccess.LoadAsync(api, service, ct);
        if (loaded.Failure is { } missing)
        {
            return HetznerServerAccess.ValueFor<IReadOnlyList<VirtualServerRestorePoint>>(missing);
        }

        var snapshots = await api.ListSnapshotsAsync(service.ServiceId, ct);
        if (snapshots.Failure is { } failure)
        {
            return HetznerServerAccess.ValueFor<IReadOnlyList<VirtualServerRestorePoint>>(failure);
        }

        IReadOnlyList<VirtualServerRestorePoint> points = snapshots.Value
            .Select(snapshot => new VirtualServerRestorePoint(
                snapshot.Reference,
                snapshot.Name,
                snapshot.CreatedAt,
                snapshot.SizeBytes))
            .ToList();
        return ValueResult<IReadOnlyList<VirtualServerRestorePoint>, PanelRefusalReason>.Done(points);
    }

    /// <summary>Makes a snapshot of a server, or finds the one an earlier request made under the same name.</summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="context">The server and the name of the snapshot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Pending</c> once the platform took the request or while the snapshot is still being made,
    /// <c>AlreadyApplied</c> for a snapshot that is ready, <c>Other</c> for an unusable snapshot or a name that is
    /// empty, <c>AccessDenied</c> for a suspended server, <c>LimitReached</c> when the project allows no more, or
    /// <c>NotFound</c>.
    /// </returns>
    public async Task<PanelActionResult> CreateAsync(
        IHetznerApi api,
        VirtualServerRestorePointCreateContext context,
        CancellationToken ct)
    {
        var loaded = await HetznerServerAccess.LoadAsync(api, context.Service, ct);
        if (loaded.Failure is { } missing)
        {
            return HetznerServerAccess.ActionFor(missing);
        }

        if (await _state.IsSuspendedAsync(context.Service.ServiceId, ct))
        {
            return HetznerServerAccess.AccessDenied();
        }

        if (string.IsNullOrWhiteSpace(context.Name))
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        var snapshots = await api.ListSnapshotsAsync(context.Service.ServiceId, ct);
        if (snapshots.Failure is { } listFailure)
        {
            return HetznerServerAccess.ActionFor(listFailure);
        }

        var earlier = snapshots.Value.FirstOrDefault(snapshot => snapshot.Name == context.Name);
        if (earlier is not null)
        {
            return AnswerFor(earlier);
        }

        var created = await api.CreateSnapshotAsync(loaded.Value.Id, context.Name, context.Service.ServiceId, ct);
        if (created.Failure is { } failure)
        {
            return HetznerServerAccess.ActionFor(failure);
        }

        _logger.LogInformation("Hetzner Cloud snapshot of service {ServiceId} started.", context.Service.ServiceId);
        return PanelActionResult.Pending();
    }

    /// <summary>
    /// Returns a server to a snapshot of its own service, erasing its disk. The root password the platform may
    /// generate is not returned: the contract of a restore has none, and the host offers a reset.
    /// </summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="context">The server and the id of the snapshot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c>, <c>NotFound</c> for a server or a snapshot of the service that does not exist, <c>Other</c>
    /// for a snapshot that is not ready, <c>AccessDenied</c> for a suspended server, or the platform's refusal.
    /// </returns>
    /// <exception cref="HetznerApiException">The server is changing state, so the host retries.</exception>
    public async Task<PanelActionResult> RestoreAsync(
        IHetznerApi api,
        VirtualServerRestorePointContext context,
        CancellationToken ct)
    {
        var loaded = await HetznerServerAccess.LoadAsync(api, context.Service, ct);
        if (loaded.Failure is { } missing)
        {
            return HetznerServerAccess.ActionFor(missing);
        }

        if (await _state.IsSuspendedAsync(context.Service.ServiceId, ct))
        {
            return HetznerServerAccess.AccessDenied();
        }

        HetznerServerAccess.RequireSettled(loaded.Value);
        var found = await FindAsync(api, context, ct);
        if (found.Failure is { } notFound)
        {
            return HetznerServerAccess.ActionFor(notFound);
        }

        if (found.Value.Status != HetznerImageStatus.Available)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        var rebuilt = await api.RebuildAsync(loaded.Value.Id, found.Value.Reference, ct);
        if (rebuilt.Failure is { } failure)
        {
            return HetznerServerAccess.ActionFor(failure);
        }

        _logger.LogInformation("Hetzner Cloud server of service {ServiceId} restored.", context.Service.ServiceId);
        return PanelActionResult.Done();
    }

    /// <summary>
    /// Deletes a snapshot of the service. An image that is gone, or is not the service's, is already deleted.
    /// </summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="context">The server and the id of the snapshot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c>, <c>AlreadyApplied</c>, <c>NotFound</c> for a server the project does not hold, or the
    /// platform's refusal, such as a snapshot under delete protection.
    /// </returns>
    public async Task<PanelActionResult> DeleteAsync(
        IHetznerApi api,
        VirtualServerRestorePointContext context,
        CancellationToken ct)
    {
        var loaded = await HetznerServerAccess.LoadAsync(api, context.Service, ct);
        if (loaded.Failure is { } missing)
        {
            return HetznerServerAccess.ActionFor(missing);
        }

        var found = await FindAsync(api, context, ct);
        if (found.Failure is { } notFound)
        {
            return notFound == HetznerFailure.NotFound
                ? PanelActionResult.AlreadyDone()
                : HetznerServerAccess.ActionFor(notFound);
        }

        var deleted = await api.DeleteSnapshotAsync(found.Value.Id, ct);
        if (deleted.Failure is { } failure)
        {
            return failure == HetznerFailure.NotFound
                ? PanelActionResult.AlreadyDone()
                : HetznerServerAccess.ActionFor(failure);
        }

        _logger.LogInformation("Hetzner Cloud snapshot of service {ServiceId} deleted.", context.Service.ServiceId);
        return PanelActionResult.Done();
    }

    /// <summary>Answers a create for a snapshot the service already holds under the name.</summary>
    /// <param name="snapshot">The snapshot.</param>
    /// <returns>
    /// <c>AlreadyApplied</c> for a ready snapshot, <c>Pending</c> while it is being made, otherwise <c>Other</c>.
    /// </returns>
    private static PanelActionResult AnswerFor(HetznerSnapshot snapshot)
    {
        return snapshot.Status switch
        {
            HetznerImageStatus.Available => PanelActionResult.AlreadyDone(),
            HetznerImageStatus.Creating => PanelActionResult.Pending(),
            _ => PanelActionResult.Refused(PanelRefusalReason.Other),
        };
    }

    /// <summary>Finds the snapshot of the service an id names.</summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="context">The service and the id of the snapshot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The snapshot, or <c>NotFound</c> when the id names no snapshot of the service, or the list's refusal.
    /// </returns>
    private static async Task<HetznerResult<HetznerSnapshot>> FindAsync(
        IHetznerApi api,
        VirtualServerRestorePointContext context,
        CancellationToken ct)
    {
        if (!HetznerReferences.TryParse(context.RestorePointId, out var id))
        {
            return HetznerResult<HetznerSnapshot>.Fail(HetznerFailure.NotFound);
        }

        var snapshots = await api.ListSnapshotsAsync(context.Service.ServiceId, ct);
        if (snapshots.Failure is { } failure)
        {
            return HetznerResult<HetznerSnapshot>.Fail(failure);
        }

        var found = snapshots.Value.FirstOrDefault(snapshot => snapshot.Id == id);
        return found is null
            ? HetznerResult<HetznerSnapshot>.Fail(HetznerFailure.NotFound)
            : HetznerResult<HetznerSnapshot>.Accept(found);
    }
}
