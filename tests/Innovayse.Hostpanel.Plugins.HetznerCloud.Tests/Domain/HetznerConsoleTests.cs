using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Domain;

/// <summary>The console address and the secrets of the Domain records.</summary>
public sealed class HetznerConsoleTests
{
    /// <summary>The address and the password become one address with the password in the fragment.</summary>
    [Fact]
    public void From_AddressAndPassword_PutsThePasswordInTheFragment()
    {
        var console = HetznerConsole.From("wss://console.example.test/ws/abc", "pa ss&1");

        Assert.NotNull(console);
        Assert.Equal("wss://console.example.test/ws/abc#password=pa%20ss%261", console.Url);
    }

    /// <summary>An address that is not a plain absolute wss address, or an empty password, gives no console.</summary>
    /// <param name="address">The address.</param>
    /// <param name="password">The password.</param>
    [Theory]
    [InlineData(null, "pw")]
    [InlineData("", "pw")]
    [InlineData("https://console.example.test/ws", "pw")]
    [InlineData("/ws/abc", "pw")]
    [InlineData("wss://console.example.test/ws#x", "pw")]
    [InlineData("wss://console.example.test/ws", "")]
    [InlineData("wss://console.example.test/ws", null)]
    public void From_Unusable_IsNull(string? address, string? password)
    {
        Assert.Null(HetznerConsole.From(address, password));
    }

    /// <summary>The records that hold a secret print it masked.</summary>
    [Fact]
    public void Secrets_PrintMasked()
    {
        var console = HetznerConsole.From("wss://console.example.test/ws/abc", "vnc-secret-4412");
        var password = new HetznerRootPassword("Generated-pass-7731");

        Assert.DoesNotContain("vnc-secret-4412", console?.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("console.example.test", console?.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Generated-pass-7731", password.ToString(), StringComparison.Ordinal);
        Assert.Contains("null", new HetznerRootPassword(null).ToString(), StringComparison.Ordinal);
    }
}
