using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Domain;

/// <summary>The conversion of sizes to bytes.</summary>
public sealed class HetznerSizesTests
{
    /// <summary>Gigabytes become bytes, fractions included.</summary>
    [Fact]
    public void ToBytes_Gigabytes_AreMultiplied()
    {
        Assert.Equal(4L * 1_073_741_824, HetznerSizes.ToBytes(4));
        Assert.Equal(536_870_912L, HetznerSizes.ToBytes(0.5));
        Assert.Equal(0L, HetznerSizes.ToBytes(0));
    }

    /// <summary>A missing, negative, not a number or absurdly large figure is no figure.</summary>
    /// <param name="value">The figure.</param>
    [Theory]
    [InlineData(null)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.MaxValue)]
    public void ToBytes_Unusable_IsNull(double? value)
    {
        Assert.Null(HetznerSizes.ToBytes(value));
    }
}
