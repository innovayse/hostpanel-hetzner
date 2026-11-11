using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Application;

/// <summary>
/// Start, stop, reboot, suspend and unsuspend. Every operation reads the server first and acts only when its state is
/// not already the wanted one, so a repeat is a success. Hetzner Cloud has no suspension: a suspended server is powered
/// off (a hard power off) and carries the <see cref="HetznerLabels.SuspendedKey"/> label, and a start, a reboot, a plan
/// change, a rebuild, a password reset and a console are refused for it until the label is removed. The label is
/// written before the power off, so a client cannot start a server between the two steps.
/// </summary>
internal sealed class HetznerPowerOperations
{
    /// <summary>Structured logger; it receives only service ids.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the operations.</summary>
    /// <param name="logger">Structured logger.</param>
    public HetznerPowerOperations(ILogger logger)
    {
        _logger = logger;
    }

    /// <summary>Powers a server on.</summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="service">The service and its server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>AlreadyApplied</c> for a running server, <c>AccessDenied</c> for a suspended one, otherwise the outcome of
    /// the power on.
    /// </returns>
    /// <exception cref="HetznerApiException">The server is changing state, so the host retries.</exception>
    public async Task<PanelActionResult> StartAsync(IHetznerApi api, PanelService service, CancellationToken ct)
    {
        var loaded = await HetznerServerAccess.LoadAsync(api, service, ct);
        if (loaded.Failure is { } missing)
        {
            return HetznerServerAccess.ActionFor(missing);
        }

        var server = loaded.Value;
        if (server.IsSuspended)
        {
            return HetznerServerAccess.AccessDenied();
        }

        if (server.Status == HetznerServerStatus.Running)
        {
            return PanelActionResult.AlreadyDone();
        }

        HetznerServerAccess.RequireSettled(server);
        var started = await api.PowerOnAsync(server.Id, ct);
        if (started.Failure is null)
        {
            _logger.LogInformation("Hetzner Cloud server of service {ServiceId} powered on.", service.ServiceId);
        }

        return HetznerServerAccess.ActionFor(started, PanelActionResult.Done());
    }

    /// <summary>Powers a server off.</summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="service">The service and its server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><c>AlreadyApplied</c> for a server that is off, otherwise the outcome of the power off.</returns>
    /// <exception cref="HetznerApiException">The server is changing state, so the host retries.</exception>
    public async Task<PanelActionResult> StopAsync(IHetznerApi api, PanelService service, CancellationToken ct)
    {
        var loaded = await HetznerServerAccess.LoadAsync(api, service, ct);
        if (loaded.Failure is { } missing)
        {
            return HetznerServerAccess.ActionFor(missing);
        }

        var server = loaded.Value;
        if (server.Status == HetznerServerStatus.Off)
        {
            return PanelActionResult.AlreadyDone();
        }

        HetznerServerAccess.RequireSettled(server);
        var stopped = await api.PowerOffAsync(server.Id, ct);
        if (stopped.Failure is null)
        {
            _logger.LogInformation("Hetzner Cloud server of service {ServiceId} powered off.", service.ServiceId);
        }

        return HetznerServerAccess.ActionFor(stopped, PanelActionResult.Done());
    }

    /// <summary>Restarts a server.</summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="service">The service and its server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>AccessDenied</c> for a suspended server, <c>Other</c> for a server that is off (it is started, not
    /// restarted), otherwise the outcome of the reboot.
    /// </returns>
    /// <exception cref="HetznerApiException">The server is changing state, so the host retries.</exception>
    public async Task<PanelActionResult> RebootAsync(IHetznerApi api, PanelService service, CancellationToken ct)
    {
        var loaded = await HetznerServerAccess.LoadAsync(api, service, ct);
        if (loaded.Failure is { } missing)
        {
            return HetznerServerAccess.ActionFor(missing);
        }

        var server = loaded.Value;
        if (server.IsSuspended)
        {
            return HetznerServerAccess.AccessDenied();
        }

        HetznerServerAccess.RequireSettled(server);
        if (server.Status == HetznerServerStatus.Off)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        var rebooted = await api.RebootAsync(server.Id, ct);
        if (rebooted.Failure is null)
        {
            _logger.LogInformation("Hetzner Cloud server of service {ServiceId} rebooted.", service.ServiceId);
        }

        return HetznerServerAccess.ActionFor(rebooted, PanelActionResult.Done());
    }

    /// <summary>Suspends a server: marks it, then powers it off.</summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="service">The service and its server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>AlreadyApplied</c> for a server that is marked and off, otherwise <c>Succeeded</c> once both steps are in
    /// place.
    /// </returns>
    /// <exception cref="HetznerApiException">The server is changing state, so the host retries.</exception>
    public async Task<PanelActionResult> SuspendAsync(IHetznerApi api, PanelService service, CancellationToken ct)
    {
        var loaded = await HetznerServerAccess.LoadAsync(api, service, ct);
        if (loaded.Failure is { } missing)
        {
            return HetznerServerAccess.ActionFor(missing);
        }

        var server = loaded.Value;
        HetznerServerAccess.RequireSettled(server);
        var changed = false;
        if (!server.IsSuspended)
        {
            var suspendedLabels = HetznerLabels.WithSuspended(server.Labels, suspended: true);
            var marked = await api.SetLabelsAsync(server.Id, suspendedLabels, ct);
            if (marked.Failure is { } notMarked)
            {
                return HetznerServerAccess.ActionFor(notMarked);
            }

            changed = true;
        }

        if (server.Status == HetznerServerStatus.Running)
        {
            var stopped = await api.PowerOffAsync(server.Id, ct);
            if (stopped.Failure is { } notStopped)
            {
                return HetznerServerAccess.ActionFor(notStopped);
            }

            changed = true;
        }

        if (changed)
        {
            _logger.LogInformation("Hetzner Cloud server of service {ServiceId} suspended.", service.ServiceId);
        }

        return changed ? PanelActionResult.Done() : PanelActionResult.AlreadyDone();
    }

    /// <summary>Lifts a suspension by removing the mark. The server stays off until the host starts it.</summary>
    /// <param name="api">The client of the project.</param>
    /// <param name="service">The service and its server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>AlreadyApplied</c> for a server that is not marked, otherwise the outcome of removing the mark.
    /// </returns>
    public async Task<PanelActionResult> UnsuspendAsync(IHetznerApi api, PanelService service, CancellationToken ct)
    {
        var loaded = await HetznerServerAccess.LoadAsync(api, service, ct);
        if (loaded.Failure is { } missing)
        {
            return HetznerServerAccess.ActionFor(missing);
        }

        var server = loaded.Value;
        if (!server.IsSuspended)
        {
            return PanelActionResult.AlreadyDone();
        }

        var liftedLabels = HetznerLabels.WithSuspended(server.Labels, suspended: false);
        var cleared = await api.SetLabelsAsync(server.Id, liftedLabels, ct);
        if (cleared.Failure is null)
        {
            _logger.LogInformation("Hetzner Cloud server of service {ServiceId} unsuspended.", service.ServiceId);
        }

        return HetznerServerAccess.ActionFor(cleared, PanelActionResult.Done());
    }
}
