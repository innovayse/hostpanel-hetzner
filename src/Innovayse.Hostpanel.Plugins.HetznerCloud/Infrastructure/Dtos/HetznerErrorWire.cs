using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>
/// The error member of an error answer, or of a failed action. Only the short code is read; the message is never read,
/// kept or logged.
/// </summary>
/// <param name="Code">The platform's short error code, or <see langword="null"/> when there is none.</param>
internal sealed record HetznerErrorWire([property: JsonPropertyName("code")] string? Code);
