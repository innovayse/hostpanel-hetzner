using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Domain;

/// <summary>The cloud-init text that authorizes an SSH key.</summary>
public sealed class HetznerUserDataTests
{
    /// <summary>The key types of OpenSSH are accepted.</summary>
    /// <param name="key">The key.</param>
    [Theory]
    [InlineData("ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIExample user@example.test")]
    [InlineData("ecdsa-sha2-nistp256 AAAAE2VjZHNhExample")]
    [InlineData("sk-ssh-ed25519@openssh.com AAAAGnNrLXNzaExample")]
    public void IsValidKey_OpenSshKey_IsAccepted(string key)
    {
        Assert.True(HetznerUserData.IsValidKey(key));
    }

    /// <summary>Anything that is not one line of an OpenSSH key is refused.</summary>
    /// <param name="key">The key.</param>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("password123")]
    [InlineData("ssh-ed25519 AAAA\nruncmd: [reboot]")]
    [InlineData("ssh-ed25519 AAAA\r")]
    public void IsValidKey_Anything_Else_IsRefused(string key)
    {
        Assert.False(HetznerUserData.IsValidKey(key));
    }

    /// <summary>A key longer than the limit is refused.</summary>
    [Fact]
    public void IsValidKey_TooLong_IsRefused()
    {
        Assert.False(HetznerUserData.IsValidKey("ssh-rsa " + new string('A', HetznerUserData.MaxKeyLength)));
    }

    /// <summary>
    /// The key is written as one quoted string under the root user, so a quote in it cannot add a line.
    /// </summary>
    [Fact]
    public void AuthorizeRootKey_WritesOneQuotedLine()
    {
        var text = HetznerUserData.AuthorizeRootKey("ssh-ed25519 AAAA\"x user");

        Assert.StartsWith("#cloud-config\n", text, StringComparison.Ordinal);
        Assert.Contains("- name: root", text, StringComparison.Ordinal);
        Assert.Contains("\"ssh-ed25519 AAAA\\u0022x user\"", text, StringComparison.Ordinal);
        Assert.Equal(6, text.Split('\n').Length);
    }
}
