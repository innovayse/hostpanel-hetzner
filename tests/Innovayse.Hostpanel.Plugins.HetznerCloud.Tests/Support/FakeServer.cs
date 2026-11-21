namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;

/// <summary>One server the fake Hetzner Cloud holds.</summary>
internal sealed class FakeServer
{
    /// <summary>Gets or sets the numeric id.</summary>
    public long Id { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the status word, such as <c>running</c> or <c>off</c>.</summary>
    public string Status { get; set; } = "running";

    /// <summary>Gets or sets the name of the server type.</summary>
    public string TypeName { get; set; } = "cx22";

    /// <summary>Gets or sets the size of the primary disk in gigabytes.</summary>
    public int DiskGigabytes { get; set; } = 40;

    /// <summary>Gets or sets the labels.</summary>
    public Dictionary<string, string> Labels { get; set; } = [];

    /// <summary>Gets or sets a value indicating whether the server is protected against deletion.</summary>
    public bool DeleteProtected { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether another action holds the server, so every change answers locked.
    /// </summary>
    public bool Locked { get; set; }

    /// <summary>Gets or sets the user data the server was created with, or <see langword="null"/>.</summary>
    public string? UserData { get; set; }

    /// <summary>Gets or sets the name of the image the server runs, or <see langword="null"/>.</summary>
    public string? Image { get; set; }

    /// <summary>Gets or sets the name of the location the server was created in, or <see langword="null"/>.</summary>
    public string? Location { get; set; }

    /// <summary>Gets or sets a value indicating whether the automatic daily backup is switched on.</summary>
    public bool BackupsEnabled { get; set; }

    /// <summary>Gets or sets the ids of the firewalls the server was created behind.</summary>
    public List<long> FirewallIds { get; set; } = [];

    /// <summary>Gets or sets the ids of the private networks the server was created in.</summary>
    public List<long> NetworkIds { get; set; } = [];
}
