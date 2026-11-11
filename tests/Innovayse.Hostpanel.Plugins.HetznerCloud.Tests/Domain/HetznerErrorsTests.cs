using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Domain;

/// <summary>Which answers of Hetzner Cloud are clear, final refusals, and which leave the outcome unknown.</summary>
public sealed class HetznerErrorsTests
{
    /// <summary>The clear refusals are recognised from the status and the code together.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="code">The error code.</param>
    /// <param name="expected">The failure.</param>
    [Theory]
    [InlineData(404, "not_found", HetznerFailure.NotFound)]
    [InlineData(401, "unauthorized", HetznerFailure.AccessDenied)]
    [InlineData(403, "forbidden", HetznerFailure.AccessDenied)]
    [InlineData(403, "resource_limit_exceeded", HetznerFailure.LimitReached)]
    [InlineData(409, "uniqueness_error", HetznerFailure.NameTaken)]
    [InlineData(422, "uniqueness_error", HetznerFailure.NameTaken)]
    [InlineData(403, "protected", HetznerFailure.Protected)]
    public void Classify_ClearRefusal_ReturnsTheFailure(int status, string code, HetznerFailure expected)
    {
        Assert.Equal(expected, HetznerErrors.Classify(status, code));
    }

    /// <summary>A transient or unknown answer is not classified, so the caller throws and the host retries.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="code">The error code, or <see langword="null"/>.</param>
    [Theory]
    [InlineData(429, "rate_limit_exceeded")]
    [InlineData(423, "locked")]
    [InlineData(500, "server_error")]
    [InlineData(503, "unavailable")]
    [InlineData(422, "invalid_input")]
    [InlineData(422, "placement_error")]
    [InlineData(404, null)]
    [InlineData(404, "something_else")]
    [InlineData(500, "not_found")]
    [InlineData(200, "not_found")]
    [InlineData(401, "forbidden")]
    [InlineData(502, null)]
    public void Classify_TransientOrUnknown_ReturnsNull(int status, string? code)
    {
        Assert.Null(HetznerErrors.Classify(status, code));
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
        Assert.Equal(expected, HetznerErrors.ToRefusal(failure));
    }

    /// <summary>
    /// A missing resource is not a refusal: asking for its reason
    /// throws, so no caller can turn it into one by accident.
    /// </summary>
    [Fact]
    public void ToRefusal_NotFound_Throws()
    {
        Assert.Throws<HetznerApiException>(() => HetznerErrors.ToRefusal(HetznerFailure.NotFound));
    }

    /// <summary>Only a short lower case identifier is ever repeated in a message.</summary>
    /// <param name="code">The code.</param>
    /// <param name="expected">What is kept, or <see langword="null"/>.</param>
    [Theory]
    [InlineData("rate_limit_exceeded", "rate_limit_exceeded")]
    [InlineData("Server named web-0142 failed", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void SafeCode_KeepsOnlyIdentifiers(string? code, string? expected)
    {
        Assert.Equal(expected, HetznerErrors.SafeCode(code));
    }

    /// <summary>A code longer than the limit is not repeated.</summary>
    [Fact]
    public void SafeCode_TooLong_IsDropped()
    {
        Assert.Null(HetznerErrors.SafeCode(new string('a', HetznerErrors.MaxCodeLength + 1)));
    }
}
