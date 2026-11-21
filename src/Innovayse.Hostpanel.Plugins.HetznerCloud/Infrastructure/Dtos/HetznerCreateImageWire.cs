using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>The body of a call that makes an image of a server.</summary>
/// <param name="Type">The kind of image, <c>snapshot</c>.</param>
/// <param name="Description">The description of the image: the name the host chose.</param>
/// <param name="Labels">The labels of the image, which record the service it belongs to.</param>
internal sealed record HetznerCreateImageWire(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("labels")] IReadOnlyDictionary<string, string> Labels);
