using System.Globalization;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>
/// A server of Hetzner Cloud as far as the plugin needs to know it. Whether the host suspended it is not a fact of the
/// platform: the plugin keeps that in its own store (see <c>IHetznerServiceState</c>).
/// </summary>
/// <param name="Id">The platform's numeric id of the server; its decimal text is the provisioning reference.</param>
/// <param name="Name">The server name, unique in the project.</param>
/// <param name="Status">The status the platform reports.</param>
/// <param name="PlanName">The name of the server type the server runs on.</param>
/// <param name="Labels">Every label the server carries.</param>
/// <param name="Ipv4Address">The primary IPv4 address, or <see langword="null"/> when the server has none yet.</param>
/// <param name="Ipv6Address">The primary IPv6 address, or <see langword="null"/> when the server has none yet.</param>
/// <param name="MemoryBytes">
/// The memory of the plan in bytes, or <see langword="null"/> when the platform does not say.
/// </param>
/// <param name="DiskBytes">
/// The size of the primary disk in bytes, or <see langword="null"/> when the platform does not say.
/// </param>
/// <param name="OutgoingTrafficBytes">
/// The outgoing traffic of the current period in bytes, or <see langword="null"/> when the platform does not say.
/// </param>
/// <param name="IncludedTrafficBytes">
/// The outgoing traffic the plan includes in bytes, or <see langword="null"/> when the platform does not say.
/// </param>
/// <param name="BackupsEnabled">
/// Whether the automatic daily backup is switched on; <see langword="false"/> when the platform does not say.
/// </param>
public sealed record HetznerServer(
    long Id,
    string Name,
    HetznerServerStatus Status,
    string PlanName,
    IReadOnlyDictionary<string, string> Labels,
    string? Ipv4Address,
    string? Ipv6Address,
    long? MemoryBytes,
    long? DiskBytes,
    long? OutgoingTrafficBytes,
    long? IncludedTrafficBytes,
    bool BackupsEnabled = false)
{
    /// <summary>Gets the provisioning reference of the server: its id as decimal text.</summary>
    public string Reference => Id.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Gets the power state the platform reports; a status in between has none. A suspension is not part of it: the
    /// plugin keeps that in its own store.
    /// </summary>
    /// <exception cref="InvalidOperationException">The status is not a value of the enum.</exception>
    public VirtualServerPowerState? PowerState
    {
        get
        {
            return Status switch
            {
                HetznerServerStatus.Running => VirtualServerPowerState.Running,
                HetznerServerStatus.Off => VirtualServerPowerState.Stopped,
                HetznerServerStatus.Initializing => VirtualServerPowerState.Provisioning,
                HetznerServerStatus.Starting => VirtualServerPowerState.Provisioning,
                HetznerServerStatus.Migrating => VirtualServerPowerState.Provisioning,
                HetznerServerStatus.Rebuilding => VirtualServerPowerState.Provisioning,
                HetznerServerStatus.Stopping => null,
                HetznerServerStatus.Deleting => null,
                HetznerServerStatus.Unknown => null,
                _ => throw new InvalidOperationException("The server status is not a known value."),
            };
        }
    }
}
