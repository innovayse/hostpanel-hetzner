using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>An action, the unit of work behind a change of a server.</summary>
/// <param name="Id">The numeric id of the action.</param>
/// <param name="Status">The status word.</param>
/// <param name="Error">The error of a failed action, or <see langword="null"/>.</param>
internal sealed record HetznerActionWire(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("error")] HetznerErrorWire? Error);
