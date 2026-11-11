using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>The body of a call that replaces the labels of a server.</summary>
/// <param name="Labels">Every label the server is to carry afterwards.</param>
internal sealed record HetznerLabelsWire(
    [property: JsonPropertyName("labels")]
    IReadOnlyDictionary<string, string> Labels);
