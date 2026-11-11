using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>The body of a rebuild call.</summary>
/// <param name="Image">The name of the system image to install.</param>
internal sealed record HetznerRebuildWire([property: JsonPropertyName("image")] string Image);
