using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>The metrics block of a metrics answer.</summary>
/// <param name="TimeSeries">The series by name, or <see langword="null"/>.</param>
internal sealed record HetznerMetricsWire(
    [property: JsonPropertyName("time_series")] Dictionary<string, HetznerSeriesWire>? TimeSeries);
