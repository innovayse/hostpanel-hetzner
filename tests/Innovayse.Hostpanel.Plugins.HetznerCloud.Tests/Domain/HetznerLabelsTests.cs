using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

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

        var suspended = HetznerLabels.WithSuspended(labels, suspended: true);
        var lifted = HetznerLabels.WithSuspended(suspended, suspended: false);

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

    /// <summary>The resume marker is written and read back for each state, and removed by None.</summary>
    /// <param name="mark">The marker.</param>
    /// <param name="value">The label value on the wire.</param>
    [Theory]
    [InlineData(HetznerPlanChangeMark.WasRunning, "was-running")]
    [InlineData(HetznerPlanChangeMark.WasOff, "was-off")]
    public void WithPlanChange_WritesTheMarkerAndKeepsTheOtherLabels(HetznerPlanChangeMark mark, string value)
    {
        var labels = new Dictionary<string, string> { ["team"] = "blue", [HetznerLabels.SuspendedKey] = "true" };

        var marked = HetznerLabels.WithPlanChange(labels, mark);
        var unmarked = HetznerLabels.WithPlanChange(marked, HetznerPlanChangeMark.None);

        Assert.Equal("hostpanel-plan-change", HetznerLabels.PlanChangeKey);
        Assert.Equal(value, marked[HetznerLabels.PlanChangeKey]);
        Assert.Equal(mark, HetznerLabels.PlanChangeOf(marked));
        Assert.Equal("blue", marked["team"]);
        Assert.Equal(HetznerPlanChangeMark.None, HetznerLabels.PlanChangeOf(unmarked));
        Assert.Equal(2, unmarked.Count);
        Assert.Equal("blue", unmarked["team"]);
        Assert.True(HetznerLabels.IsSuspended(unmarked));
        Assert.Equal(HetznerPlanChangeMark.None, HetznerLabels.PlanChangeOf(labels));
    }

    /// <summary>A marker value the plugin did not write is no marker.</summary>
    [Fact]
    public void PlanChangeOf_ForeignValue_IsNone()
    {
        var labels = new Dictionary<string, string> { [HetznerLabels.PlanChangeKey] = "someone-else" };

        Assert.Equal(HetznerPlanChangeMark.None, HetznerLabels.PlanChangeOf(labels));
    }

    /// <summary>A marker that is not a value of the enum cannot be written.</summary>
    [Fact]
    public void WithPlanChange_MarkOutsideTheEnum_Throws()
    {
        var labels = new Dictionary<string, string>();
        var unknown = (HetznerPlanChangeMark)99;

        Assert.Throws<ArgumentOutOfRangeException>(() => HetznerLabels.WithPlanChange(labels, unknown));
    }
}
