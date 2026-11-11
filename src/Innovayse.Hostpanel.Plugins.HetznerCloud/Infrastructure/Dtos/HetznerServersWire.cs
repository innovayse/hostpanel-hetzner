using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>The answer that holds a page of servers.</summary>
/// <param name="Servers">The servers on the page, or <see langword="null"/>.</param>
/// <param name="Meta">The meta block, or <see langword="null"/>.</param>
internal sealed record HetznerServersWire(
    [property: JsonPropertyName("servers")] List<HetznerServerWire>? Servers,
    [property: JsonPropertyName("meta")] HetznerMetaWire? Meta);
