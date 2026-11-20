using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>One price of a server type; only the member that says where the server type is offered.</summary>
/// <param name="Location">The name of the location the price is for, or <see langword="null"/>.</param>
internal sealed record HetznerPriceWire([property: JsonPropertyName("location")] string? Location);
