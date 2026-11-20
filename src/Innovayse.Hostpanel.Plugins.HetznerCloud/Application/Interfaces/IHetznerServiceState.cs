using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Application.Interfaces;

/// <summary>
/// What the plugin remembers about a service that Hetzner Cloud has no place for: whether the host suspended it, and
/// how far a plan change has got. It lives in the plugin's own store, keyed by the host's service id, so a label
/// someone else wrote on the server is never touched and the labels of the customer stay clean.
/// </summary>
public interface IHetznerServiceState
{
    /// <summary>Tells whether the host suspended a service.</summary>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when the service is suspended.</returns>
    Task<bool> IsSuspendedAsync(int serviceId, CancellationToken ct);

    /// <summary>Records that a service is suspended, or that it no longer is.</summary>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <param name="suspended"><see langword="true"/> to mark it suspended, <see langword="false"/> to clear.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the store holds the new state.</returns>
    Task SetSuspendedAsync(int serviceId, bool suspended, CancellationToken ct);

    /// <summary>Reads the resume marker of a plan change.</summary>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// What the marker says; <see cref="HetznerPlanChangeMark.None"/> when there is none or it holds a value the plugin
    /// did not write.
    /// </returns>
    Task<HetznerPlanChangeMark> PlanChangeOfAsync(int serviceId, CancellationToken ct);

    /// <summary>Writes the resume marker of a plan change, or removes it.</summary>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <param name="mark">The marker to write; <see cref="HetznerPlanChangeMark.None"/> removes it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the store holds the new state.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mark"/> is not a value of the enum.</exception>
    Task SetPlanChangeAsync(int serviceId, HetznerPlanChangeMark mark, CancellationToken ct);

    /// <summary>Removes every mark of a service, so a deleted service leaves no key behind in the store.</summary>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the store holds no mark of the service.</returns>
    Task ClearAsync(int serviceId, CancellationToken ct);
}
