using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>Reads the provisioning reference of a server: the platform's numeric id as decimal text.</summary>
public static class HetznerReferences
{
    /// <summary>Reads a reference.</summary>
    /// <param name="reference">The reference the host stored, or <see langword="null"/> when it has none.</param>
    /// <param name="id">The id when the reference is one the plugin issued.</param>
    /// <returns>
    /// <see langword="true"/> when the reference is a positive whole number; anything else is not a server the plugin
    /// created.
    /// </returns>
    public static bool TryParse(string? reference, out long id)
    {
        return long.TryParse(reference, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0;
    }
}
