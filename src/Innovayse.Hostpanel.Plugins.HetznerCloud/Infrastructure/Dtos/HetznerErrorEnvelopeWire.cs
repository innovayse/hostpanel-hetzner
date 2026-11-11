using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>The body of an error answer.</summary>
/// <param name="Error">The error, or <see langword="null"/> when the body holds none.</param>
internal sealed record HetznerErrorEnvelopeWire([property: JsonPropertyName("error")] HetznerErrorWire? Error);
