using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>A server as Hetzner Cloud describes it; only the members the plugin reads.</summary>
/// <param name="Id">The numeric id.</param>
/// <param name="Name">The server name.</param>
/// <param name="Status">The status word.</param>
/// <param name="Labels">The labels, or <see langword="null"/> when the answer has none.</param>
/// <param name="ServerType">The server type the server runs on.</param>
/// <param name="PublicNet">The public network.</param>
/// <param name="PrimaryDiskSize">The size of the primary disk in gigabytes.</param>
/// <param name="OutgoingTraffic">The outgoing traffic of the current period in bytes.</param>
/// <param name="IncludedTraffic">The outgoing traffic the plan includes in bytes.</param>
/// <param name="BackupWindow">
/// The time window of the daily backup, or <see langword="null"/> when the automatic backup is not switched on.
/// </param>
internal sealed record HetznerServerWire(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("labels")] Dictionary<string, string>? Labels,
    [property: JsonPropertyName("server_type")] HetznerServerTypeWire? ServerType,
    [property: JsonPropertyName("public_net")] HetznerPublicNetWire? PublicNet,
    [property: JsonPropertyName("primary_disk_size")] double? PrimaryDiskSize,
    [property: JsonPropertyName("outgoing_traffic")] long? OutgoingTraffic,
    [property: JsonPropertyName("included_traffic")] long? IncludedTraffic,
    [property: JsonPropertyName("backup_window")] string? BackupWindow);
