namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>The numbers a Hetzner Cloud API address is built from when the host saved nothing more specific.</summary>
public static class HetznerConnectionDefaults
{
    /// <summary>The port the API answers on; the host never guesses a port for a plugin.</summary>
    public const int Port = 443;

    /// <summary>The lowest TCP port an address may carry.</summary>
    public const int MinPort = 1;

    /// <summary>The highest TCP port an address may carry.</summary>
    public const int MaxPort = 65535;
}
