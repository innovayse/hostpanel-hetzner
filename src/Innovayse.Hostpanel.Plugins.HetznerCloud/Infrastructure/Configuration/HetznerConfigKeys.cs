using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;

/// <summary>
/// The keys of the plugin's settings, exactly as <c>plugin.json</c> declares them. They are the names of
/// <see cref="HetznerOptionKeys"/>, which a product option shares.
/// </summary>
public static class HetznerConfigKeys
{
    /// <summary>The name of the location new servers are created in, for example <c>fsn1</c>; optional.</summary>
    public const string Location = HetznerOptionKeys.Location;

    /// <summary>The id of the firewall every new server is put behind; optional.</summary>
    public const string FirewallId = HetznerOptionKeys.FirewallId;

    /// <summary>The id of the private network every new server is attached to; optional.</summary>
    public const string NetworkId = HetznerOptionKeys.NetworkId;
}
