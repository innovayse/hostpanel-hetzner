namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>
/// What the metrics of a server reported over the last few minutes. A figure the platform did not report is
/// <see langword="null"/>.
/// </summary>
/// <param name="CpuPercent">The share of processor time in use, from 0 to 100, or <see langword="null"/>.</param>
public sealed record HetznerReadings(double? CpuPercent)
{
    /// <summary>The most the load can be, in percent.</summary>
    public const double FullLoad = 100;

    /// <summary>The number of decimals the load is rounded to.</summary>
    private const int LoadDecimals = 2;

    /// <summary>Works out the load from the latest sample of the processor series.</summary>
    /// <param name="percent">The latest value of the series in percent, or <see langword="null"/> for none.</param>
    /// <returns>
    /// The readings, with the value rounded to two decimals and held between 0 and 100, or no load when the sample is
    /// missing, not a number or negative.
    /// </returns>
    public static HetznerReadings FromCpu(double? percent)
    {
        if (percent is not { } value || !double.IsFinite(value) || value < 0)
        {
            return new HetznerReadings((double?)null);
        }

        return new HetznerReadings(Math.Round(Math.Min(value, FullLoad), LoadDecimals));
    }
}
