using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Infrastructure;

/// <summary>
/// The state of the services in the plugin store: one key per service and kind, present only while it holds.
/// </summary>
public sealed class HetznerServiceStateTests
{
    /// <summary>Gets the store the state is kept in.</summary>
    private InMemoryPluginStore Store { get; } = new();

    /// <summary>Gets the state under test.</summary>
    private HetznerServiceState State => new(Store);

    /// <summary>A service that was never marked is neither suspended nor in a plan change.</summary>
    [Fact]
    public async Task NewService_HasNoMarks()
    {
        Assert.False(await State.IsSuspendedAsync(42, CancellationToken.None));
        Assert.Equal(HetznerPlanChangeMark.None, await State.PlanChangeOfAsync(42, CancellationToken.None));
    }

    /// <summary>A suspension is kept for its own service only, and clearing it removes the key.</summary>
    [Fact]
    public async Task Suspended_IsKeptPerServiceAndClearedByRemovingTheKey()
    {
        await State.SetSuspendedAsync(42, true, CancellationToken.None);

        Assert.True(await State.IsSuspendedAsync(42, CancellationToken.None));
        Assert.False(await State.IsSuspendedAsync(43, CancellationToken.None));
        Assert.NotNull(await Store.GetAsync("suspended:42", CancellationToken.None));

        await State.SetSuspendedAsync(42, false, CancellationToken.None);

        Assert.False(await State.IsSuspendedAsync(42, CancellationToken.None));
        Assert.Null(await Store.GetAsync("suspended:42", CancellationToken.None));
    }

    /// <summary>Clearing a service removes both of its keys and leaves the other services alone.</summary>
    [Fact]
    public async Task Clear_RemovesEveryKeyOfTheServiceOnly()
    {
        await State.SetSuspendedAsync(42, true, CancellationToken.None);
        await State.SetPlanChangeAsync(42, HetznerPlanChangeMark.WasRunning, CancellationToken.None);
        await State.SetSuspendedAsync(43, true, CancellationToken.None);

        await State.ClearAsync(42, CancellationToken.None);

        Assert.Null(await Store.GetAsync("suspended:42", CancellationToken.None));
        Assert.Null(await Store.GetAsync("plan-change:42", CancellationToken.None));
        Assert.True(await State.IsSuspendedAsync(43, CancellationToken.None));
    }

    /// <summary>The resume marker keeps what the server did before the change, and None removes the key.</summary>
    /// <param name="mark">The marker.</param>
    /// <param name="text">The text the store holds.</param>
    [Theory]
    [InlineData(HetznerPlanChangeMark.WasRunning, "was-running")]
    [InlineData(HetznerPlanChangeMark.WasOff, "was-off")]
    public async Task PlanChange_IsKeptAsTextAndRemovedByNone(HetznerPlanChangeMark mark, string text)
    {
        await State.SetPlanChangeAsync(42, mark, CancellationToken.None);

        Assert.Equal(mark, await State.PlanChangeOfAsync(42, CancellationToken.None));
        Assert.Equal(text, await Store.GetAsync("plan-change:42", CancellationToken.None));
        Assert.False(await State.IsSuspendedAsync(42, CancellationToken.None));

        await State.SetPlanChangeAsync(42, HetznerPlanChangeMark.None, CancellationToken.None);

        Assert.Equal(HetznerPlanChangeMark.None, await State.PlanChangeOfAsync(42, CancellationToken.None));
        Assert.Null(await Store.GetAsync("plan-change:42", CancellationToken.None));
    }

    /// <summary>A value the plugin did not write reads as no plan change.</summary>
    [Fact]
    public async Task PlanChange_ForeignValue_IsNone()
    {
        await Store.SetAsync("plan-change:42", "someone-else", CancellationToken.None);

        Assert.Equal(HetznerPlanChangeMark.None, await State.PlanChangeOfAsync(42, CancellationToken.None));
    }

    /// <summary>A marker outside the enum has no text and is refused, never written as a guess.</summary>
    [Fact]
    public async Task PlanChange_MarkOutsideTheEnum_Throws()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => State.SetPlanChangeAsync(42, (HetznerPlanChangeMark)99, CancellationToken.None));
        Assert.Null(await Store.GetAsync("plan-change:42", CancellationToken.None));
    }

    /// <summary>Every key the plugin writes is one the host store accepts.</summary>
    [Fact]
    public void Keys_AreValidStoreKeys()
    {
        Assert.True(PluginStoreKeys.IsValidKey(HetznerStoreKeys.Suspended(int.MaxValue)));
        Assert.True(PluginStoreKeys.IsValidKey(HetznerStoreKeys.PlanChange(int.MaxValue)));
    }
}
