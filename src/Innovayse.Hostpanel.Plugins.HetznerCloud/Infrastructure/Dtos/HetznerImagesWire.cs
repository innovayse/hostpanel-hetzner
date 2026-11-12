using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>The answer that holds a page of images.</summary>
/// <param name="Images">The images on the page, or <see langword="null"/>.</param>
/// <param name="Meta">The meta block, or <see langword="null"/>.</param>
internal sealed record HetznerImagesWire(
    [property: JsonPropertyName("images")] List<HetznerImageWire>? Images,
    [property: JsonPropertyName("meta")] HetznerMetaWire? Meta);
