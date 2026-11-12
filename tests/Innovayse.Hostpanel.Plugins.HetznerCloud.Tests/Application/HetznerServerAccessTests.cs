using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Application;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Application;

/// <summary>What every operation on an existing server shares: the refusal reasons and the settled check.</summary>
public sealed class HetznerServerAccessTests
{
    /// <summary>Builds a server with a status.</summary>
    /// <param name="status">The status.</param>
    /// <returns>The server.</returns>
    private static HetznerServer Make(HetznerServerStatus status)
    {
        Dictionary<string, string> labels = [];
        return new HetznerServer(1042, "web-0142", status, "cx22", labels, null, null, null, null, null, null);
    }

    /// <summary>The refusal reasons the host shows.</summary>
    /// <param name="failure">The failure.</param>
    /// <param name="expected">The reason.</param>
    [Theory]
    [InlineData(HetznerFailure.AccessDenied, PanelRefusalReason.AccessDenied)]
    [InlineData(HetznerFailure.LimitReached, PanelRefusalReason.LimitReached)]
    [InlineData(HetznerFailure.NameTaken, PanelRefusalReason.NameInvalid)]
    [InlineData(HetznerFailure.Protected, PanelRefusalReason.Other)]
    public void ToRefusal_Failure_GivesTheReason(HetznerFailure failure, PanelRefusalReason expected)
    {
        Assert.Equal(expected, HetznerServerAccess.ToRefusal(failure));
    }

    /// <summary>
    /// A missing resource is not a refusal: asking for its reason throws, so no caller can turn it into one by
    /// accident.
    /// </summary>
    [Fact]
    public void ToRefusal_NotFound_Throws()
    {
        Assert.Throws<HetznerApiException>(() => HetznerServerAccess.ToRefusal(HetznerFailure.NotFound));
    }

    /// <summary>
    /// A value outside the enum is no failure the plugin knows, so it is thrown like a missing resource.
    /// </summary>
    [Fact]
    public void ToRefusal_ValueOutsideTheEnum_Throws()
    {
        Assert.Throws<HetznerApiException>(() => HetznerServerAccess.ToRefusal((HetznerFailure)99));
    }

    /// <summary>The one refusal for lack of access is AccessDenied, with and without a value.</summary>
    [Fact]
    public void AccessDenied_IsRefusedWithAccessDenied()
    {
        var action = HetznerServerAccess.AccessDenied();
        var value = HetznerServerAccess.AccessDenied<string>();

        Assert.Equal(PanelOperationOutcome.Refused, action.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, action.Reason);
        Assert.Equal(PanelOperationOutcome.Refused, value.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, value.Reason);
    }

    /// <summary>
    /// A running or a stopped server is settled; a server in between, or one of unknown status, is not.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <param name="settled">Whether an operation can act on the server.</param>
    [Theory]
    [InlineData(HetznerServerStatus.Running, true)]
    [InlineData(HetznerServerStatus.Off, true)]
    [InlineData(HetznerServerStatus.Initializing, false)]
    [InlineData(HetznerServerStatus.Starting, false)]
    [InlineData(HetznerServerStatus.Stopping, false)]
    [InlineData(HetznerServerStatus.Migrating, false)]
    [InlineData(HetznerServerStatus.Rebuilding, false)]
    [InlineData(HetznerServerStatus.Deleting, false)]
    [InlineData(HetznerServerStatus.Unknown, false)]
    public void RequireSettled_ThrowsUnlessRunningOrOff(HetznerServerStatus status, bool settled)
    {
        var check = () => HetznerServerAccess.RequireSettled(Make(status));

        if (settled)
        {
            check();
        }
        else
        {
            Assert.Throws<HetznerApiException>(check);
        }
    }
}
