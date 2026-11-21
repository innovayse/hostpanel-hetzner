using System.Text;
using Hostpanel.Sdk.Plugins.Diagnostics;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>
/// A console session of a server. Whoever holds the address controls the server, so it is a secret: the generated
/// <c>ToString</c> prints it masked.
/// </summary>
/// <param name="Url">
/// The WebSocket address of the console with the one time VNC password in its fragment,
/// <c>wss://host/path#password=value</c>. The fragment is never sent to a server, so the console page of the host can
/// split it off and use it as the VNC password.
/// </param>
public sealed record HetznerConsole(string Url)
{
    /// <summary>The scheme of the console address Hetzner Cloud issues.</summary>
    public const string Scheme = "wss";

    /// <summary>The minutes the address of a console works for, as the platform documents it.</summary>
    public const int LifetimeMinutes = 1;

    /// <summary>Gets how long the address of a console works for, counted from the moment it was issued.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(LifetimeMinutes);

    /// <summary>The name of the fragment member that carries the VNC password.</summary>
    public const string PasswordMember = "password";

    /// <summary>Builds the console address from the two members Hetzner Cloud answers.</summary>
    /// <param name="webSocketAddress">The <c>wss_url</c> member.</param>
    /// <param name="password">The <c>password</c> member, the one time VNC password.</param>
    /// <returns>
    /// The console, or <see langword="null"/> when the address is not an absolute <c>wss</c> address without a
    /// fragment, or the password is empty.
    /// </returns>
    public static HetznerConsole? From(string? webSocketAddress, string? password)
    {
        if (string.IsNullOrEmpty(password) || !Uri.TryCreate(webSocketAddress, UriKind.Absolute, out var address))
        {
            return null;
        }

        if (address.Scheme != Scheme || address.Fragment.Length > 0)
        {
            return null;
        }

        return new HetznerConsole($"{address.AbsoluteUri}#{PasswordMember}={Uri.EscapeDataString(password)}");
    }

    /// <summary>
    /// Prints the record without its secret member, so the generated <c>ToString</c> never reveals it.
    /// </summary>
    /// <param name="builder">The builder the generated <c>ToString</c> is assembling.</param>
    /// <returns>Always <see langword="true"/>: members are written.</returns>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Url = ").Append(SecretMask.Text);
        return true;
    }
}
