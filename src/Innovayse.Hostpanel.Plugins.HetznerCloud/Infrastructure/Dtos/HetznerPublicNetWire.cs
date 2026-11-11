using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>The public network of a server.</summary>
/// <param name="Ipv4">The IPv4 block, or <see langword="null"/>.</param>
/// <param name="Ipv6">The IPv6 block, or <see langword="null"/>.</param>
internal sealed record HetznerPublicNetWire(
    [property: JsonPropertyName("ipv4")] HetznerIpWire? Ipv4,
    [property: JsonPropertyName("ipv6")] HetznerIpWire? Ipv6);
