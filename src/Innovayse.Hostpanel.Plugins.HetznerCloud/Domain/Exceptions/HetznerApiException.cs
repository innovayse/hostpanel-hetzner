using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;

/// <summary>
/// An answer or a state of Hetzner Cloud that leaves the outcome of an operation unknown: a rate limit, a locked
/// server, a server error, an answer that is not the platform's JSON, an action that failed or did not finish in time,
/// a server in the middle of another change, or a platform that cannot be reached or does not answer in time. The
/// host treats the operation as unfinished and retries it. <see cref="Problem"/> says which of these it was. The
/// message names the operation, the HTTP status and a short problem, and nothing else: no response body, no address,
/// no token and no name.
/// </summary>
public sealed class HetznerApiException : Exception
{
    /// <summary>Initializes the exception for a problem that has no single HTTP status.</summary>
    /// <param name="kind">The kind of problem.</param>
    /// <param name="problem">What was wrong, in words that carry no platform text and no caller value.</param>
    public HetznerApiException(HetznerApiProblem kind, string problem)
        : base($"Hetzner Cloud: {problem}.")
    {
        Problem = kind;
    }

    /// <summary>Initializes the exception for a problem with one call that has no single HTTP status.</summary>
    /// <param name="kind">The kind of problem.</param>
    /// <param name="operation">The label of the call, for example <c>get action</c>.</param>
    /// <param name="problem">What was wrong, in words that carry no platform text and no caller value.</param>
    public HetznerApiException(HetznerApiProblem kind, string operation, string problem)
        : base($"Hetzner Cloud {operation}: {problem}.")
    {
        Problem = kind;
    }

    /// <summary>Initializes the exception for an answer of the platform.</summary>
    /// <param name="kind">The kind of problem.</param>
    /// <param name="operation">The label of the call, for example <c>get server</c>.</param>
    /// <param name="httpStatus">The HTTP status the platform answered.</param>
    /// <param name="problem">
    /// What was wrong with the answer, in words that carry no platform text and no caller value.
    /// </param>
    public HetznerApiException(HetznerApiProblem kind, string operation, int httpStatus, string problem)
        : base($"Hetzner Cloud {operation} failed with HTTP {httpStatus}: {problem}.")
    {
        Problem = kind;
    }

    /// <summary>Gets the kind of problem, so a caller does not have to read the message.</summary>
    public HetznerApiProblem Problem { get; }
}
