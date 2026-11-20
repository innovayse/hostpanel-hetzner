using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Domain;

/// <summary>The server record and the status words.</summary>
public sealed class HetznerServerTests
{
    /// <summary>Builds a server with a status.</summary>
    /// <param name="status">The status.</param>
    /// <returns>The server.</returns>
    private static HetznerServer Make(HetznerServerStatus status)
    {
        Dictionary<string, string> labels = [];
        return new HetznerServer(1042, "web-0142", status, "cx22", labels, null, null, null, null, null, null);
    }

    /// <summary>The reference is the id as text.</summary>
    [Fact]
    public void Reference_IsTheIdAsText()
    {
        Assert.Equal("1042", Make(HetznerServerStatus.Running).Reference);
    }

    /// <summary>The power state follows the status the platform reports.</summary>
    /// <param name="status">The status.</param>
    /// <param name="expected">The power state, or <see langword="null"/>.</param>
    [Theory]
    [InlineData(HetznerServerStatus.Running, VirtualServerPowerState.Running)]
    [InlineData(HetznerServerStatus.Off, VirtualServerPowerState.Stopped)]
    [InlineData(HetznerServerStatus.Initializing, VirtualServerPowerState.Provisioning)]
    [InlineData(HetznerServerStatus.Starting, VirtualServerPowerState.Provisioning)]
    [InlineData(HetznerServerStatus.Migrating, VirtualServerPowerState.Provisioning)]
    [InlineData(HetznerServerStatus.Rebuilding, VirtualServerPowerState.Provisioning)]
    [InlineData(HetznerServerStatus.Stopping, null)]
    [InlineData(HetznerServerStatus.Deleting, null)]
    [InlineData(HetznerServerStatus.Unknown, null)]
    public void PowerState_FollowsTheStatus(HetznerServerStatus status, VirtualServerPowerState? expected)
    {
        Assert.Equal(expected, Make(status).PowerState);
    }

    /// <summary>A status that is not a value of the enum has no power state: asking for it throws.</summary>
    [Fact]
    public void PowerState_StatusOutsideTheEnum_Throws()
    {
        var server = Make((HetznerServerStatus)99);

        Assert.Throws<InvalidOperationException>(() => server.PowerState);
    }

    /// <summary>Every status word is read, and an unknown one is unknown.</summary>
    [Fact]
    public void Statuses_ReadTheWords()
    {
        Assert.Equal(HetznerServerStatus.Running, HetznerServerStatuses.Parse("running"));
        Assert.Equal(HetznerServerStatus.Off, HetznerServerStatuses.Parse("off"));
        Assert.Equal(HetznerServerStatus.Deleting, HetznerServerStatuses.Parse("deleting"));
        Assert.Equal(HetznerServerStatus.Unknown, HetznerServerStatuses.Parse("exploding"));
        Assert.Equal(HetznerServerStatus.Unknown, HetznerServerStatuses.Parse(null));
        Assert.Equal(HetznerActionState.Success, HetznerActionStates.Parse("success"));
        Assert.Equal(HetznerActionState.Running, HetznerActionStates.Parse("running"));
        Assert.Equal(HetznerActionState.Error, HetznerActionStates.Parse("error"));
        Assert.Equal(HetznerActionState.Unknown, HetznerActionStates.Parse("paused"));
    }

    /// <summary>The result types carry a value or a failure, never both.</summary>
    [Fact]
    public void Results_CarryAValueOrAFailure()
    {
        var ok = HetznerResult<HetznerServer>.Accept(Make(HetznerServerStatus.Off));
        var failed = HetznerResult<HetznerServer>.Fail(HetznerFailure.NotFound);

        Assert.Null(ok.Failure);
        Assert.Equal(HetznerServerStatus.Off, ok.Value.Status);
        Assert.Equal(HetznerFailure.NotFound, failed.Failure);
        Assert.Throws<InvalidOperationException>(() => failed.Value);
        Assert.Null(HetznerResult.Accept().Failure);
        Assert.Equal(HetznerFailure.Protected, HetznerResult.Fail(HetznerFailure.Protected).Failure);
    }
}
