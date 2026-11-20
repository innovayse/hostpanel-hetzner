using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Domain;

/// <summary>What the plugin makes of the processor sample the metrics report.</summary>
public sealed class HetznerReadingsTests
{
    /// <summary>A load is rounded to two decimals and held between 0 and 100.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="expected">The load.</param>
    [Theory]
    [InlineData(30.256, 30.26)]
    [InlineData(0.0, 0.0)]
    [InlineData(100.0, 100.0)]
    [InlineData(250.0, 100.0)]
    public void FromCpu_Sample_IsRoundedAndHeld(double sample, double expected)
    {
        Assert.Equal(expected, HetznerReadings.FromCpu(sample).CpuPercent);
    }

    /// <summary>A missing, negative or not finite sample is no load at all.</summary>
    [Fact]
    public void FromCpu_MissingNegativeOrNotFinite_IsNoLoad()
    {
        Assert.Null(HetznerReadings.FromCpu(null).CpuPercent);
        Assert.Null(HetznerReadings.FromCpu(-0.5).CpuPercent);
        Assert.Null(HetznerReadings.FromCpu(double.NaN).CpuPercent);
        Assert.Null(HetznerReadings.FromCpu(double.PositiveInfinity).CpuPercent);
    }
}
