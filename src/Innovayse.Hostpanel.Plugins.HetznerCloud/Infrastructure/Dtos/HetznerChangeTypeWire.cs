using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>The body of a call that moves a server to another server type.</summary>
/// <param name="ServerType">The name of the server type.</param>
/// <param name="UpgradeDisk">Whether the disk grows to the size of the new type; that cannot be undone.</param>
internal sealed record HetznerChangeTypeWire(
    [property: JsonPropertyName("server_type")] string ServerType,
    [property: JsonPropertyName("upgrade_disk")] bool UpgradeDisk);
