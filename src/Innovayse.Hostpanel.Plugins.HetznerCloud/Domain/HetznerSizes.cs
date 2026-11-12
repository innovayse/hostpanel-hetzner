namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>Converts the sizes Hetzner Cloud reports, in gigabytes, into bytes, the unit of the host.</summary>
public static class HetznerSizes
{
    /// <summary>The number of bytes in one gigabyte as the plugin counts them (1024 * 1024 * 1024).</summary>
    public const long BytesPerGigabyte = 1_073_741_824;

    /// <summary>Converts a figure Hetzner Cloud reported to whole bytes.</summary>
    /// <param name="gigabytes">The figure, or <see langword="null"/> when the answer had none.</param>
    /// <returns>
    /// The size in bytes, or <see langword="null"/> when there is no usable figure (missing, negative or too large).
    /// </returns>
    public static long? ToBytes(double? gigabytes)
    {
        if (gigabytes is not { } value || double.IsNaN(value) || value < 0 || value > long.MaxValue / BytesPerGigabyte)
        {
            return null;
        }

        return (long)Math.Round(value * BytesPerGigabyte);
    }
}
