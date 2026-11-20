using System.Text.Json;
using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>A server type, which the host calls a plan.</summary>
/// <param name="Name">The server type name, for example the name the admin picks a plan by.</param>
/// <param name="Cores">The number of virtual processors, or <see langword="null"/>.</param>
/// <param name="Memory">The memory in gigabytes, or <see langword="null"/>.</param>
/// <param name="Disk">The disk size in gigabytes, or <see langword="null"/>.</param>
/// <param name="Prices">
/// One price per location the server type is offered in, or <see langword="null"/> when the answer has none.
/// </param>
/// <param name="Deprecation">
/// The deprecation notice of a server type that is being withdrawn, or <see langword="null"/> when there is none.
/// </param>
internal sealed record HetznerServerTypeWire(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("cores")] int? Cores,
    [property: JsonPropertyName("memory")] double? Memory,
    [property: JsonPropertyName("disk")] double? Disk,
    [property: JsonPropertyName("prices")] List<HetznerPriceWire>? Prices,
    [property: JsonPropertyName("deprecation")] JsonElement? Deprecation)
{
    /// <summary>Gets a value indicating whether the platform announced that it withdraws this server type.</summary>
    public bool IsDeprecated => Deprecation is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined };
}
