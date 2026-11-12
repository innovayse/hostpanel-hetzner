using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Domain;

/// <summary>The primary IPv6 address of a server, built from its network.</summary>
public sealed class HetznerAddressesTests
{
    /// <summary>A /64 network gives its first address.</summary>
    [Fact]
    public void Ipv6From_Network_GivesTheFirstAddress()
    {
        Assert.Equal("2001:db8:1234:5678::1", HetznerAddresses.Ipv6From("2001:db8:1234:5678::/64"));
    }

    /// <summary>Anything else gives no address, so the plugin never reports one it is not sure of.</summary>
    /// <param name="network">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2001:db8::/48")]
    [InlineData("::/64")]
    [InlineData("not an address::/64")]
    public void Ipv6From_Anything_Else_IsNull(string? network)
    {
        Assert.Null(HetznerAddresses.Ipv6From(network));
    }
}
