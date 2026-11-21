using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>An image as Hetzner Cloud describes it; only the members the plugin reads.</summary>
/// <param name="Id">The numeric id of the image.</param>
/// <param name="Name">The image name, which identifies a system image.</param>
/// <param name="Description">The display name.</param>
/// <param name="Deprecated">
/// The date from which the image is deprecated, or <see langword="null"/> for a current image.
/// </param>
/// <param name="Status">The status word.</param>
/// <param name="Created">The time the image was made, as RFC 3339 text, or <see langword="null"/>.</param>
/// <param name="ImageSize">The space the image takes in gigabytes, or <see langword="null"/> while not known.</param>
internal sealed record HetznerImageWire(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("deprecated")] string? Deprecated,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("created")] string? Created,
    [property: JsonPropertyName("image_size")] double? ImageSize);
