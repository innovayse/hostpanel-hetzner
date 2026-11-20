using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>A firewall a new server is put behind.</summary>
/// <param name="Firewall">The id of the firewall.</param>
internal sealed record HetznerFirewallWire([property: JsonPropertyName("firewall")] long Firewall);
