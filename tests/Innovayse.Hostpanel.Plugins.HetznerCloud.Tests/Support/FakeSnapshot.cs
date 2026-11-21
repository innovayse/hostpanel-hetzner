namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;

/// <summary>One snapshot image the fake Hetzner Cloud holds.</summary>
internal sealed class FakeSnapshot
{
    /// <summary>Gets or sets the numeric id of the image.</summary>
    public long Id { get; set; }

    /// <summary>Gets or sets the description, which is the name the host chose.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets the status word, such as <c>creating</c> or <c>available</c>.</summary>
    public string Status { get; set; } = "available";

    /// <summary>Gets or sets the labels.</summary>
    public Dictionary<string, string> Labels { get; set; } = [];

    /// <summary>Gets or sets the space the image takes, in gigabytes.</summary>
    public double SizeGigabytes { get; set; } = 2.5;

    /// <summary>Gets or sets a value indicating whether the image is protected against deletion.</summary>
    public bool DeleteProtected { get; set; }
}
