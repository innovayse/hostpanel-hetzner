using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Headers;
using Hostpanel.Sdk.Plugins.Provisioning;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;

/// <summary>
/// Where the Hetzner Cloud API answers and the project token the plugin signs its requests with. The API has one
/// address, <see cref="ApiHost"/> over HTTPS on the standard port, and the plugin sends a token nowhere else: a server
/// record that names another host or port gets no endpoint, so a saved record can never steer the token to a stranger.
/// The token goes only in the authorization header, never in an address, and never appears in <see cref="ToString"/>. A
/// server saved without SSL gets no endpoint either, so the token never travels in clear text.
/// </summary>
public sealed class HetznerEndpoint
{
    /// <summary>The host name of the Hetzner Cloud API, the only host the plugin talks to.</summary>
    public const string ApiHost = "api.hetzner.cloud";

    /// <summary>The scheme of the authorization header.</summary>
    private const string BearerScheme = "Bearer";

    /// <summary>The address of the API; HTTPS with no port named means the standard port 443.</summary>
    private static readonly Uri ApiAddress = new UriBuilder(Uri.UriSchemeHttps, ApiHost).Uri;

    /// <summary>The token, kept private so only the header builder can read it.</summary>
    private readonly string _token;

    /// <summary>Initializes the endpoint.</summary>
    /// <param name="token">The project token.</param>
    private HetznerEndpoint(string token)
    {
        _token = token;
    }

    /// <summary>Gets the address of the API, ending at its root.</summary>
    public Uri BaseAddress => ApiAddress;

    /// <summary>Builds the endpoint of a server the host saved.</summary>
    /// <param name="server">
    /// The server: host name, optional port, the SSL setting and the API token that holds the project token.
    /// </param>
    /// <returns>
    /// The endpoint, or <see langword="null"/> when there is no token, the token holds a space or a control character,
    /// the server is not saved with SSL, or the host name or the port is not the API's.
    /// </returns>
    public static HetznerEndpoint? TryCreate(PanelServerConnection server)
    {
        if (!server.UseSsl || !IsUsableToken(server.ApiToken) || !IsApiServer(server))
        {
            return null;
        }

        return new HetznerEndpoint(server.ApiToken);
    }

    /// <summary>Tells whether a saved token can be sent: present, with no space and no control character.</summary>
    /// <param name="token">The token, or <see langword="null"/> when none is saved.</param>
    /// <returns><see langword="true"/> when the token is usable in an authorization header.</returns>
    private static bool IsUsableToken([NotNullWhen(true)] string? token)
    {
        return !string.IsNullOrWhiteSpace(token)
            && !token.Any(character => char.IsWhiteSpace(character) || char.IsControl(character));
    }

    /// <summary>Tells whether a saved server names the API: its host name, and no port or the standard one.</summary>
    /// <param name="server">The server.</param>
    /// <returns><see langword="true"/> when requests to the server would reach the API and nothing else.</returns>
    private static bool IsApiServer(PanelServerConnection server)
    {
        return IsApiHost(server.Hostname) && (server.Port is null || server.Port == ApiAddress.Port);
    }

    /// <summary>Tells whether a host name is the API's, in any letter case.</summary>
    /// <param name="hostname">The host name, or <see langword="null"/> when none is given.</param>
    /// <returns><see langword="true"/> when the host name is <see cref="ApiHost"/>.</returns>
    private static bool IsApiHost(string? hostname)
    {
        return string.Equals(hostname, ApiHost, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Tells whether an address is the API's: HTTPS, the host <see cref="ApiHost"/> and the standard port. The sender
    /// checks the address an answer finally came from with it, so a redirect can never make the plugin act on what
    /// another host said, and an unknown address is never the API's.
    /// </summary>
    /// <param name="address">The address, or <see langword="null"/> when the answer names none.</param>
    /// <returns><see langword="true"/> when the address is on the API.</returns>
    public static bool IsApiAddress([NotNullWhen(true)] Uri? address)
    {
        return address is { IsAbsoluteUri: true }
            && address.Scheme == Uri.UriSchemeHttps
            && IsApiHost(address.Host)
            && address.Port == ApiAddress.Port;
    }

    /// <summary>Builds the address of a call.</summary>
    /// <param name="path">The path below the version segment, such as <c>servers/42</c>.</param>
    /// <param name="query">The query arguments, holding every name and value in clear text.</param>
    /// <returns>The absolute address with the arguments escaped.</returns>
    public Uri Resolve(string path, IEnumerable<KeyValuePair<string, string>> query)
    {
        var text = string.Join(
            "&",
            query.Select(pair => Uri.EscapeDataString(pair.Key) + "=" + Uri.EscapeDataString(pair.Value)));
        return new UriBuilder(BaseAddress) { Path = $"/{HetznerPaths.Version}/{path}", Query = text }.Uri;
    }

    /// <summary>Builds the authorization header of a request.</summary>
    /// <returns>The bearer header; its value is a secret.</returns>
    public AuthenticationHeaderValue Authorization()
    {
        return new AuthenticationHeaderValue(BearerScheme, _token);
    }

    /// <summary>Describes the endpoint without its token, so a log line or a failed assertion cannot leak it.</summary>
    /// <returns>The description.</returns>
    public override string ToString()
    {
        return $"HetznerEndpoint {{ BaseAddress = {BaseAddress}, Token = *** }}";
    }
}
