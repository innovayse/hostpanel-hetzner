using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>
/// A snapshot image of a server of one service. Its name is the description the plugin gave it, which is the name the
/// host chose, so a repeated request finds the snapshot it made earlier.
/// </summary>
/// <param name="Id">The platform's numeric id of the image; its decimal text is the id the host uses.</param>
/// <param name="Name">The name the host chose, kept in the description of the image.</param>
/// <param name="Status">Whether the image is still being made, ready or unusable.</param>
/// <param name="CreatedAt">When the platform made the image, or <see langword="null"/> when it does not say.</param>
/// <param name="SizeBytes">
/// The space the image takes in the platform's storage in bytes, or <see langword="null"/> while the platform does not
/// know it yet.
/// </param>
public sealed record HetznerSnapshot(
    long Id,
    string Name,
    HetznerImageStatus Status,
    DateTimeOffset? CreatedAt,
    long? SizeBytes)
{
    /// <summary>Gets the id of the snapshot as the host sees it: the decimal text of the platform's id.</summary>
    public string Reference => Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
