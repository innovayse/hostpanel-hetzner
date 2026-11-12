using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>An image as Hetzner Cloud describes it; only the members the plugin reads.</summary>
/// <param name="Name">The image name, which identifies a system image.</param>
/// <param name="Description">The display name.</param>
/// <param name="Deprecated">
/// The date from which the image is deprecated, or <see langword="null"/> for a current image.
/// </param>
internal sealed record HetznerImageWire(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("deprecated")] string? Deprecated);
