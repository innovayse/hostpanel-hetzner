using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Domain;

/// <summary>The one label the plugin keeps on a server.</summary>
public sealed class HetznerLabelsTests
{
    /// <summary>The label of a new server names the service, and only that service owns the server.</summary>
    [Fact]
    public void ForNewServer_NamesTheService()
    {
        var labels = HetznerLabels.ForNewServer(42);

        Assert.Equal("hostpanel-service", HetznerLabels.ServiceKey);
        Assert.Equal("42", labels[HetznerLabels.ServiceKey]);
        Assert.Equal([HetznerLabels.ServiceKey], labels.Keys.ToArray());
        Assert.True(HetznerLabels.IsOwnedBy(labels, 42));
        Assert.False(HetznerLabels.IsOwnedBy(labels, 43));
        Assert.False(HetznerLabels.IsOwnedBy(new Dictionary<string, string>(), 42));
    }

    /// <summary>The service of a server is read from its label, and only from a whole number.</summary>
    /// <param name="value">The label value, or <see langword="null"/> for a server without the label.</param>
    /// <param name="expected">The service id, or <see langword="null"/> for none.</param>
    [Theory]
    [InlineData("42", 42)]
    [InlineData("0", 0)]
    [InlineData("4x", null)]
    [InlineData("-4", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ServiceIdOf_Label_IsReadOnlyAsAWholeNumber(string? value, int? expected)
    {
        var labels = new Dictionary<string, string> { ["team"] = "blue" };
        if (value is not null)
        {
            labels[HetznerLabels.ServiceKey] = value;
        }

        Assert.Equal(expected, HetznerLabels.ServiceIdOf(labels));
    }
}
