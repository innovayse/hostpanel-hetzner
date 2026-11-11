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

    /// <summary>A server saved with SSL and a token gets an HTTPS address on the default port.</summary>
    [Fact]
    public void TryCreate_Usable_BuildsAnHttpsAddress()
    {
        var endpoint = HetznerEndpoint.TryCreate(Saved());

        Assert.NotNull(endpoint);
        Assert.Equal("https", endpoint.BaseAddress.Scheme);
        Assert.Equal(ProviderHarness.Host, endpoint.BaseAddress.Host);
        Assert.Equal(443, endpoint.BaseAddress.Port);
    }

    /// <summary>A saved port is honoured.</summary>
    [Fact]
    public void TryCreate_WithPort_UsesIt()
    {
        Assert.Equal(8443, HetznerEndpoint.TryCreate(Saved(port: 8443))!.BaseAddress.Port);
    }

    /// <summary>
    /// A record that cannot be used gets no endpoint: no token, a space or
    /// a control character in it, no SSL, a bad host name or a bad port.
    /// </summary>
    /// <param name="host">The host name.</param>
    /// <param name="port">The port.</param>
    /// <param name="useSsl">The SSL setting.</param>
    /// <param name="token">The token.</param>
    [Theory]
    [InlineData(ProviderHarness.Host, null, true, null)]
    [InlineData(ProviderHarness.Host, null, true, "")]
    [InlineData(ProviderHarness.Host, null, true, "two words")]
    [InlineData(ProviderHarness.Host, null, true, "line\nbreak")]
    [InlineData(ProviderHarness.Host, null, false, FakeHetznerCloud.Token)]
    [InlineData("", null, true, FakeHetznerCloud.Token)]
    [InlineData("bad host name", null, true, FakeHetznerCloud.Token)]
    [InlineData(ProviderHarness.Host, 0, true, FakeHetznerCloud.Token)]
    [InlineData(ProviderHarness.Host, 70000, true, FakeHetznerCloud.Token)]
    public void TryCreate_Unusable_GivesNothing(string host, int? port, bool useSsl, string? token)
    {
        Assert.Null(HetznerEndpoint.TryCreate(Saved(host, port, useSsl, token)));
    }

    /// <summary>An address carries the version, the path and the escaped arguments, and never the token.</summary>
    [Fact]
    public void Resolve_BuildsTheAddress()
    {
        var endpoint = HetznerEndpoint.TryCreate(Saved())!;

        var address = endpoint.Resolve("servers", [new KeyValuePair<string, string>("name", "a b&c")]);

        Assert.Equal($"https://{ProviderHarness.Host}/v1/servers?name=a%20b%26c", address.AbsoluteUri);
        Assert.DoesNotContain(FakeHetznerCloud.Token, address.AbsoluteUri, StringComparison.Ordinal);
    }

    /// <summary>
    /// The authorization is a bearer header, and neither the
    /// endpoint's text nor its header text elsewhere shows the token.
    /// </summary>
    [Fact]
    public void Authorization_IsABearerHeaderAndToStringHidesTheToken()
    {
        var endpoint = HetznerEndpoint.TryCreate(Saved())!;

        Assert.Equal("Bearer " + FakeHetznerCloud.Token, endpoint.Authorization().ToString());
        Assert.DoesNotContain(FakeHetznerCloud.Token, endpoint.ToString(), StringComparison.Ordinal);
    }
}
