using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Domain;

/// <summary>Which answers of Hetzner Cloud are clear, final refusals, and which leave the outcome unknown.</summary>
public sealed class HetznerErrorsTests
{
    /// <summary>The clear refusals are recognised from the exact status and the code together.</summary>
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

    /// <summary>
    /// A transient or unknown answer is not classified, so the caller throws and the host retries. A refusal code on a
    /// status it does not go with is unknown too: only the exact statuses count, not the whole 4xx range, and a rate
    /// limit (429) stays a rate limit even when it carries a limit code.
    /// </summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="code">The error code, or <see langword="null"/>.</param>
    [Theory]
    [InlineData(429, "rate_limit_exceeded")]
    [InlineData(429, "resource_limit_exceeded")]
    [InlineData(429, "uniqueness_error")]
    [InlineData(429, "protected")]
    [InlineData(400, "resource_limit_exceeded")]
    [InlineData(400, "uniqueness_error")]
    [InlineData(400, "protected")]
    [InlineData(404, "protected")]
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

    /// <summary>An answer that is not a clear refusal is named by its HTTP status alone.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="expected">The kind of problem.</param>
    [Theory]
    [InlineData(429, HetznerApiProblem.RateLimited)]
    [InlineData(423, HetznerApiProblem.Locked)]
    [InlineData(500, HetznerApiProblem.ServerError)]
    [InlineData(503, HetznerApiProblem.ServerError)]
    [InlineData(404, HetznerApiProblem.Unexpected)]
    [InlineData(422, HetznerApiProblem.Unexpected)]
    [InlineData(302, HetznerApiProblem.Unexpected)]
    public void ProblemOf_Status_NamesTheKind(int status, HetznerApiProblem expected)
    {
        Assert.Equal(expected, HetznerErrors.ProblemOf(status));
    }
}
