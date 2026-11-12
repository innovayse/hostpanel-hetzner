using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>The body of a create call.</summary>
/// <param name="Name">The server name.</param>
/// <param name="ServerType">The name of the server type.</param>
/// <param name="Image">The name of the system image.</param>
/// <param name="Labels">The labels the server is created with.</param>
/// <param name="StartAfterCreate">Whether the platform starts the server once it is created.</param>
/// <param name="UserData">
/// The cloud-init configuration, or <see langword="null"/> for none; left out of the body when <see langword="null"/>.
/// </param>
internal sealed record HetznerCreateServerWire(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("server_type")] string ServerType,
    [property: JsonPropertyName("image")] string Image,
    [property: JsonPropertyName("labels")] IReadOnlyDictionary<string, string> Labels,
    [property: JsonPropertyName("start_after_create")] bool StartAfterCreate,
    [property: JsonPropertyName("user_data")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? UserData);
