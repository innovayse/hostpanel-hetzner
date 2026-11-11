using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Headers;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;

/// <summary>
/// Where one Hetzner Cloud API answers and the project token the plugin signs its requests with. The token goes only
/// in the authorization header, never in an address, and never appears in <see cref="ToString"/>. The plugin sends a
/// token over HTTPS only: a server saved without SSL gets no endpoint, so the token can never travel in clear text.
/// </summary>
public sealed class HetznerEndpoint
{
    /// <summary>The scheme of the authorization header.</summary>
    private const string BearerScheme = "Bearer";

    /// <summary>The token, kept private so only the header builder can read it.</summary>
    private readonly string _token;

    /// <summary>Initializes the endpoint.</summary>
    /// <param name="baseAddress">The address of the API, ending at its root.</param>
    /// <param name="token">The project token.</param>
    private HetznerEndpoint(Uri baseAddress, string token)
    {
        BaseAddress = baseAddress;
        _token = token;
    }

    /// <summary>Gets the address of the API, ending at its root.</summary>
    public Uri BaseAddress { get; }

    /// <summary>Builds the endpoint of a server the host saved.</summary>
    /// <param name="server">
    /// The server: host name, optional port, the SSL setting and the API token that holds the project token.
    /// </param>
    /// <returns>
    /// The endpoint, or <see langword="null"/> when there is no token, the token holds a space or a
    /// control character, the server is not saved with SSL, or the host name or the port cannot be used.
    /// </returns>
    public static HetznerEndpoint? TryCreate(PanelServerConnection server)
    {
        if (!server.UseSsl || !IsUsableToken(server.ApiToken))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(server.Hostname) || Uri.CheckHostName(server.Hostname) == UriHostNameType.Unknown)
        {
            return null;
        }

        var port = server.Port ?? HetznerConnectionDefaults.Port;
        if (port is < HetznerConnectionDefaults.MinPort or > HetznerConnectionDefaults.MaxPort)
        {
            return null;
        }

        var baseAddress = new UriBuilder(Uri.UriSchemeHttps, server.Hostname, port).Uri;
        return new HetznerEndpoint(baseAddress, server.ApiToken);
    }

    /// <summary>Tells whether a saved token can be sent: present, with no space and no control character.</summary>
    /// <param name="token">The token, or <see langword="null"/> when none is saved.</param>
    /// <returns><see langword="true"/> when the token is usable in an authorization header.</returns>
    private static bool IsUsableToken([NotNullWhen(true)] string? token)
    {
        return !string.IsNullOrWhiteSpace(token)
            && !token.Any(character => char.IsWhiteSpace(character) || char.IsControl(character));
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
