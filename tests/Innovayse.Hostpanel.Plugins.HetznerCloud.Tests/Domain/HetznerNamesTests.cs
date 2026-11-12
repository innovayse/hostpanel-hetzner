using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Domain;

/// <summary>The rule for a server name.</summary>
public sealed class HetznerNamesTests
{
    /// <summary>Host names made of lower case labels are accepted.</summary>
    /// <param name="name">The name.</param>
    [Theory]
    [InlineData("web-0142")]
    [InlineData("a")]
    [InlineData("shop.example")]
    [InlineData("0day")]
    public void IsValid_HostName_IsAccepted(string name)
    {
        Assert.True(HetznerNames.IsValid(name));
    }

    /// <summary>Anything that is not a lower case host name is refused.</summary>
    /// <param name="name">The name, or <see langword="null"/>.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Web-1")]
    [InlineData("-web")]
    [InlineData("web-")]
    [InlineData("web_1")]
    [InlineData("web..1")]
    [InlineData("web 1")]
    [InlineData(".web")]
    [InlineData("web.")]
    public void IsValid_Malformed_IsRefused(string? name)
    {
        Assert.False(HetznerNames.IsValid(name));
    }

    /// <summary>The length limits of a label and of the whole name hold.</summary>
    [Fact]
    public void IsValid_Lengths_AreBounded()
    {
        Assert.True(HetznerNames.IsValid(new string('a', HetznerNames.MaxLabelLength)));
        Assert.False(HetznerNames.IsValid(new string('a', HetznerNames.MaxLabelLength + 1)));
        Assert.False(
            HetznerNames.IsValid(string.Join('.', Enumerable.Repeat(new string('a', HetznerNames.MaxLabelLength), 5))));
    }
}
