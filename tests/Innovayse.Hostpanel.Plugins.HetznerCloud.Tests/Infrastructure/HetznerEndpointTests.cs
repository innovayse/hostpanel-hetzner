using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Infrastructure;

/// <summary>Where the plugin sends its requests and how it signs them.</summary>
public sealed class HetznerEndpointTests
{
    /// <summary>Builds a saved server.</summary>
    /// <param name="host">The host name.</param>
    /// <param name="port">The port, or <see langword="null"/>.</param>
    /// <param name="useSsl">The SSL setting.</param>
    /// <param name="token">The token, or <see langword="null"/>.</param>
    /// <returns>The server.</returns>
    private static PanelServerConnection Saved(
        string host = ProviderHarness.Host,
        int? port = null,
        bool useSsl = true,
        string? token = FakeHetznerCloud.Token)
    {
        return new PanelServerConnection(7, "cloud-one", host, null, port, useSsl, null, null, token);
    }

    /// <summary>A server saved with SSL and a token gets the HTTPS address of the API on the standard port.</summary>
    [Fact]
    public void TryCreate_Usable_BuildsTheAddressOfTheApi()
    {
        var endpoint = HetznerEndpoint.TryCreate(Saved());

        Assert.NotNull(endpoint);
        Assert.Equal("https", endpoint.BaseAddress.Scheme);
        Assert.Equal("api.hetzner.cloud", endpoint.BaseAddress.Host);
        Assert.Equal(443, endpoint.BaseAddress.Port);
    }

    /// <summary>The standard port named in the record, and a host name in any letter case, are the API's.</summary>
    /// <param name="host">The host name.</param>
    /// <param name="port">The port.</param>
    [Theory]
    [InlineData("api.hetzner.cloud", 443)]
    [InlineData("API.Hetzner.Cloud", null)]
    public void TryCreate_ApiHostAndStandardPort_IsAccepted(string host, int? port)
    {
        var endpoint = HetznerEndpoint.TryCreate(Saved(host, port));

        Assert.NotNull(endpoint);
        Assert.Equal("api.hetzner.cloud", endpoint.BaseAddress.Host);
        Assert.Equal(443, endpoint.BaseAddress.Port);
    }

    /// <summary>
    /// A record that names another host or another port gets no endpoint, so the token can never be sent anywhere but
    /// the API: a stranger's host, a look-alike, an internal address, a name that only ends in the API's, and a port
    /// other than 443.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="port">The port.</param>
    [Theory]
    [InlineData("api.hetzner.example.test", null)]
    [InlineData("evil.example.test", null)]
    [InlineData("api.hetzner.cloud.evil.example.test", null)]
    [InlineData("evilapi.hetzner.cloud", null)]
    [InlineData("169.254.169.254", null)]
    [InlineData("localhost", null)]
    [InlineData("api.hetzner.cloud", 8443)]
    [InlineData("api.hetzner.cloud", 80)]
    [InlineData("api.hetzner.cloud", 0)]
    [InlineData("api.hetzner.cloud", 70000)]
    public void TryCreate_ForeignHostOrPort_GivesNothing(string host, int? port)
    {
        Assert.Null(HetznerEndpoint.TryCreate(Saved(host, port)));
    }

    /// <summary>
    /// A record that cannot be used gets no endpoint: no token, a space or a control character in it, no SSL, or an
    /// empty or malformed host name.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="useSsl">The SSL setting.</param>
    /// <param name="token">The token.</param>
    [Theory]
    [InlineData(ProviderHarness.Host, true, null)]
    [InlineData(ProviderHarness.Host, true, "")]
    [InlineData(ProviderHarness.Host, true, "two words")]
    [InlineData(ProviderHarness.Host, true, "line\nbreak")]
    [InlineData(ProviderHarness.Host, false, FakeHetznerCloud.Token)]
    [InlineData("", true, FakeHetznerCloud.Token)]
    [InlineData("bad host name", true, FakeHetznerCloud.Token)]
    public void TryCreate_Unusable_GivesNothing(string host, bool useSsl, string? token)
    {
        Assert.Null(HetznerEndpoint.TryCreate(Saved(host, null, useSsl, token)));
    }

    /// <summary>An address carries the version, the path and the escaped arguments, and never the token.</summary>
    [Fact]
    public void Resolve_BuildsTheAddress()
    {
        var endpoint = HetznerEndpoint.TryCreate(Saved())!;

        var address = endpoint.Resolve("servers", [new KeyValuePair<string, string>("name", "a b&c")]);

        Assert.Equal("https://api.hetzner.cloud/v1/servers?name=a%20b%26c", address.AbsoluteUri);
        Assert.DoesNotContain(FakeHetznerCloud.Token, address.AbsoluteUri, StringComparison.Ordinal);
    }

    /// <summary>
    /// The authorization is a bearer header, and neither the endpoint's text nor its header text elsewhere shows the
    /// token.
    /// </summary>
    [Fact]
    public void Authorization_IsABearerHeaderAndToStringHidesTheToken()
    {
        var endpoint = HetznerEndpoint.TryCreate(Saved())!;

        Assert.Equal("Bearer " + FakeHetznerCloud.Token, endpoint.Authorization().ToString());
        Assert.DoesNotContain(FakeHetznerCloud.Token, endpoint.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Only HTTPS on the API host and the standard port is the API's address, in any letter case.</summary>
    /// <param name="address">The address.</param>
    /// <param name="expected">Whether it is the API's.</param>
    [Theory]
    [InlineData("https://api.hetzner.cloud/v1/servers/1", true)]
    [InlineData("https://API.Hetzner.Cloud:443/v1/servers/1", true)]
    [InlineData("http://api.hetzner.cloud/v1/servers/1", false)]
    [InlineData("https://api.hetzner.cloud:8443/v1/servers/1", false)]
    [InlineData("https://other.example.test/v1/servers/1", false)]
    [InlineData("https://api.hetzner.cloud.example.test/v1/servers/1", false)]
    [InlineData("https://sub.api.hetzner.cloud/v1/servers/1", false)]
    public void IsApiAddress_Address_IsTheApiOnlyOnItsHostSchemeAndPort(string address, bool expected)
    {
        Assert.Equal(expected, HetznerEndpoint.IsApiAddress(new Uri(address)));
    }

    /// <summary>A missing or relative address is never the API's.</summary>
    [Fact]
    public void IsApiAddress_MissingOrRelative_IsNotTheApi()
    {
        Assert.False(HetznerEndpoint.IsApiAddress(null));
        Assert.False(HetznerEndpoint.IsApiAddress(new Uri("/v1/servers/1", UriKind.Relative)));
    }
}
