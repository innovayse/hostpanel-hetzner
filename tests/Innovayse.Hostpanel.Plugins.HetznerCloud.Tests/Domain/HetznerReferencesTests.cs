using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Domain;

/// <summary>Reading the provisioning reference of a server.</summary>
public sealed class HetznerReferencesTests
{
    /// <summary>A positive whole number is a reference.</summary>
    [Fact]
    public void TryParse_PositiveNumber_IsAReference()
    {
        Assert.True(HetznerReferences.TryParse("1042", out var id));
        Assert.Equal(1042L, id);
    }

    /// <summary>Nothing else is a server the plugin created.</summary>
    /// <param name="reference">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("12a")]
    [InlineData("1 2")]
    [InlineData("+7")]
    public void TryParse_Anything_Else_IsNot(string? reference)
    {
        Assert.False(HetznerReferences.TryParse(reference, out _));
    }
}
