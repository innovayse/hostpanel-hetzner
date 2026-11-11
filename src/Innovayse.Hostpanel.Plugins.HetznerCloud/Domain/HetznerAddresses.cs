using System.Net;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>
/// Reads the addresses of a server. Hetzner Cloud reports the IPv6 of a server as its /64 network, and the server's own
/// address is the first one in it, so the plugin builds that address from the network.
/// </summary>
public static class HetznerAddresses
{
    /// <summary>The end of the /64 network text Hetzner Cloud reports, as in <c>2001:db8:1234:5678::/64</c>.</summary>
    public const string NetworkSuffix = "::/64";

    /// <summary>The end of the first address of that network, as in <c>2001:db8:1234:5678::1</c>.</summary>
    public const string HostSuffix = "::1";

    /// <summary>Builds the primary IPv6 address of a server from the network text.</summary>
    /// <param name="network">The <c>ip</c> member of the server's IPv6 block, or <see langword="null"/>.</param>
    /// <returns>
    /// The address, or <see langword="null"/> when the text is missing or not a /64 network written with a trailing
    /// <c>::</c>.
    /// </returns>
    public static string? Ipv6From(string? network)
    {
        if (string.IsNullOrWhiteSpace(network) || !network.EndsWith(NetworkSuffix, StringComparison.Ordinal))
        {
            return null;
        }

        var prefix = network[..^NetworkSuffix.Length];
        if (prefix.Length == 0)
        {
            return null;
        }

        var address = prefix + HostSuffix;
        return IPAddress.TryParse(address, out _) ? address : null;
    }
}
