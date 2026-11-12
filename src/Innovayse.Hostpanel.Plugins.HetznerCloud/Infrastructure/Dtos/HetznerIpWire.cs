using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>The address block of a server: an IPv4 address, or an IPv6 network.</summary>
/// <param name="Ip">The address, or the network in CIDR form for IPv6.</param>
internal sealed record HetznerIpWire([property: JsonPropertyName("ip")] string? Ip);
