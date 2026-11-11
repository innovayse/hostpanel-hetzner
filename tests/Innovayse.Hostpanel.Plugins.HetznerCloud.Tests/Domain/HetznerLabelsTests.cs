using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Domain;

/// <summary>The labels the plugin keeps on a server.</summary>
public sealed class HetznerLabelsTests
{
    /// <summary>A new server is labelled with its service.</summary>
    [Fact]
    public void ForNewServer_RecordsTheService()
    {
        var labels = HetznerLabels.ForNewServer(42);

        Assert.Equal("42", labels[HetznerLabels.ServiceKey]);
        Assert.True(HetznerLabels.IsOwnedBy(labels, 42));
        Assert.False(HetznerLabels.IsOwnedBy(labels, 43));
        Assert.False(HetznerLabels.IsOwnedBy(new Dictionary<string, string>(), 42));
    }

    /// <summary>Suspending adds the mark and keeps every other label; lifting removes only the mark.</summary>
    [Fact]
    public void WithSuspended_KeepsTheOtherLabels()
    {
        var labels = new Dictionary<string, string> { ["team"] = "blue", [HetznerLabels.ServiceKey] = "42" };

        var suspended = HetznerLabels.WithSuspended(labels, true);
        var lifted = HetznerLabels.WithSuspended(suspended, false);

        Assert.True(HetznerLabels.IsSuspended(suspended));
        Assert.Equal("blue", suspended["team"]);
        Assert.False(HetznerLabels.IsSuspended(lifted));
        Assert.Equal(2, lifted.Count);
        Assert.Equal("blue", lifted["team"]);
        Assert.Equal("42", lifted[HetznerLabels.ServiceKey]);
        Assert.False(HetznerLabels.IsSuspended(labels));
    }

    /// <summary>A label with another value than the mark's does not suspend.</summary>
    [Fact]
    public void IsSuspended_OtherValue_IsFalse()
    {
        Assert.False(HetznerLabels.IsSuspended(new Dictionary<string, string> { [HetznerLabels.SuspendedKey] = "no" }));
    }
}
