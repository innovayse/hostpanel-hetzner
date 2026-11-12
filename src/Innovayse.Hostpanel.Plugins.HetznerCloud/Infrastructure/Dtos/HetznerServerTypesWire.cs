using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>The answer that holds a page of server types.</summary>
/// <param name="ServerTypes">The server types on the page, or <see langword="null"/>.</param>
/// <param name="Meta">The meta block, or <see langword="null"/>.</param>
internal sealed record HetznerServerTypesWire(
    [property: JsonPropertyName("server_types")] List<HetznerServerTypeWire>? ServerTypes,
    [property: JsonPropertyName("meta")] HetznerMetaWire? Meta);
