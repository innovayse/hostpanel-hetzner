using System.Text.Json;
using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>One time series of a metrics answer.</summary>
/// <param name="Values">
/// The samples, each a pair of a time in seconds since the epoch and the value as text, or <see langword="null"/>.
/// </param>
internal sealed record HetznerSeriesWire(
    [property: JsonPropertyName("values")] List<List<JsonElement>>? Values);
