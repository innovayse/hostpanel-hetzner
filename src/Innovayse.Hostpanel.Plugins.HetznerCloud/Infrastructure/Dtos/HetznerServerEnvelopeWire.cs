using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>The answer that holds one server.</summary>
/// <param name="Server">The server, or <see langword="null"/>.</param>
internal sealed record HetznerServerEnvelopeWire([property: JsonPropertyName("server")] HetznerServerWire? Server);
