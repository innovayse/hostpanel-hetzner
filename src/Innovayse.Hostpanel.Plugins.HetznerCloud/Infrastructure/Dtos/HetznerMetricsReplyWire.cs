using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>The answer of a metrics call.</summary>
/// <param name="Metrics">The metrics block, or <see langword="null"/>.</param>
internal sealed record HetznerMetricsReplyWire([property: JsonPropertyName("metrics")] HetznerMetricsWire? Metrics);
