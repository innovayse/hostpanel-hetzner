namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>
/// The names of the choices a server can be created with: the keys of the plugin settings that serve as the default for
/// every server, and the keys of the product options of one product, which win over the setting of the same name.
/// </summary>
public static class HetznerOptionKeys
{
    /// <summary>The name of the location a server is created in, for example <c>fsn1</c>.</summary>
    public const string Location = "location";

    /// <summary>The id of the firewall a server is put behind.</summary>
    public const string FirewallId = "firewallId";

    /// <summary>The id of the private network a server is attached to.</summary>
    public const string NetworkId = "networkId";

    /// <summary>
    /// Whether the automatic daily backup is switched on for the server, <c>true</c> or <c>false</c>. A product option
    /// only: the paid backup is a choice of the product, never a default of the whole plugin.
    /// </summary>
    public const string Backups = "backups";
}
