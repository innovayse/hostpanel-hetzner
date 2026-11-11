using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

/// <summary>
/// The answer to a call that changes something or reads an action. Every such call answers an action; a create also
/// answers
/// the server, the root password and the actions that follow it, a rebuild and a password reset answer the root
/// password,
/// and a console request answers the address and the VNC password. The password members are secrets.
/// </summary>
/// <param name="Server">The server of a create, or <see langword="null"/>.</param>
/// <param name="Action">The action, or <see langword="null"/>.</param>
/// <param name="NextActions">
/// The actions that follow a create, such as the one that starts the server, or <see langword="null"/>.
/// </param>
/// <param name="RootPassword">The generated root password, or <see langword="null"/>. Secret.</param>
/// <param name="WebSocketAddress">The WebSocket address of a console, or <see langword="null"/>. Secret.</param>
/// <param name="Password">The VNC password of a console, or <see langword="null"/>. Secret.</param>
internal sealed record HetznerCommandReplyWire(
    [property: JsonPropertyName("server")] HetznerServerWire? Server,
    [property: JsonPropertyName("action")] HetznerActionWire? Action,
    [property: JsonPropertyName("next_actions")] List<HetznerActionWire>? NextActions,
    [property: JsonPropertyName("root_password")] string? RootPassword,
    [property: JsonPropertyName("wss_url")] string? WebSocketAddress,
    [property: JsonPropertyName("password")] string? Password)
{
    /// <summary>
    /// Prints the record without its secret members, so the generated <c>ToString</c> never reveals them.
    /// </summary>
    /// <param name="builder">The builder the generated <c>ToString</c> is assembling.</param>
    /// <returns>Always <see langword="true"/>: members are written.</returns>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Server = ").Append(Server);
        builder.Append(", Action = ").Append(Action);
        builder.Append(", Secrets = ***");
        return true;
    }
}
