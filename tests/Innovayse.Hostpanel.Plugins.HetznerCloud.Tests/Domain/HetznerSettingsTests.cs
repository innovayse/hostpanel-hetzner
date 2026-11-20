using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Domain;

/// <summary>The settings the operator saves for the plugin, all of them optional.</summary>
public sealed class HetznerSettingsTests
{
    /// <summary>A plugin saved before the settings existed asks for nothing: the platform chooses.</summary>
    [Fact]
    public void Read_NothingSaved_AsksForNothing()
    {
        var settings = HetznerSettings.Read(null, null, null);

        Assert.NotNull(settings);
        Assert.Null(settings.Location);
        Assert.Null(settings.FirewallId);
        Assert.Null(settings.NetworkId);
    }

    /// <summary>Empty text counts as not saved.</summary>
    [Fact]
    public void Read_EmptyText_AsksForNothing()
    {
        var settings = HetznerSettings.Read("  ", "", " ");

        Assert.NotNull(settings);
        Assert.Null(settings.Location);
        Assert.Null(settings.FirewallId);
        Assert.Null(settings.NetworkId);
    }

    /// <summary>Saved values are used, trimmed.</summary>
    [Fact]
    public void Read_SavedValues_AreUsed()
    {
        var settings = HetznerSettings.Read(" fsn1 ", "4711", " 9001 ");

        Assert.NotNull(settings);
        Assert.Equal("fsn1", settings.Location);
        Assert.Equal(4711L, settings.FirewallId);
        Assert.Equal(9001L, settings.NetworkId);
    }

    /// <summary>The host may store a number setting with a zero fraction; it reads as the same whole number.</summary>
    /// <param name="text">The stored text of an id.</param>
    [Theory]
    [InlineData("4711")]
    [InlineData("4711.0")]
    [InlineData(" 4711.00 ")]
    public void Read_IdWithOrWithoutZeroFraction_IsTheSameNumber(string text)
    {
        var settings = HetznerSettings.Read(null, text, text);

        Assert.NotNull(settings);
        Assert.Equal(4711L, settings.FirewallId);
        Assert.Equal(4711L, settings.NetworkId);
    }

    /// <summary>
    /// A location that is not a lower case name, or an id that is not a positive whole number, makes the whole
    /// configuration unusable, so nothing half understood reaches the platform.
    /// </summary>
    /// <param name="location">The location text.</param>
    /// <param name="firewallId">The firewall id text.</param>
    /// <param name="networkId">The network id text.</param>
    [Theory]
    [InlineData("FSN1", null, null)]
    [InlineData("fsn 1", null, null)]
    [InlineData("fsn1\",\"x", null, null)]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456789", null, null)]
    [InlineData(null, "0", null)]
    [InlineData(null, "-1", null)]
    [InlineData(null, "1.5", null)]
    [InlineData(null, "0.0", null)]
    [InlineData(null, "4711.5", null)]
    [InlineData(null, "1e3", null)]
    [InlineData(null, "12ab", null)]
    [InlineData(null, null, "abc")]
    [InlineData(null, null, "99999999999999999999")]
    public void Read_UnusableValue_IsNull(string? location, string? firewallId, string? networkId)
    {
        Assert.Null(HetznerSettings.Read(location, firewallId, networkId));
    }
}
