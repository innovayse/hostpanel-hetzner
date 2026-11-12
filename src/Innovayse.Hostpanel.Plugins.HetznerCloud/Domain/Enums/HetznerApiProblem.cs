namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

/// <summary>
/// Why an operation ended with an exception instead of an outcome: the kind of problem, so a caller and a test can tell
/// them apart without reading a message. Every kind leaves the result unknown and the host retries. The values start
/// at 1.
/// </summary>
public enum HetznerApiProblem
{
    /// <summary>The platform answered 429: the project sent too many requests.</summary>
    RateLimited = 1,

    /// <summary>The platform answered with a status of 500 or above.</summary>
    ServerError = 2,

    /// <summary>The platform answered 423: another action holds the server.</summary>
    Locked = 3,

    /// <summary>
    /// The platform answered a status or a code the plugin has no rule for, or a resource turned up missing where it
    /// had to exist.
    /// </summary>
    Unexpected = 4,

    /// <summary>
    /// The answer is not the platform's: it is not the expected JSON, lacks a member the plugin cannot do without, is
    /// larger than the plugin reads, or a list does not end.
    /// </summary>
    InvalidAnswer = 5,

    /// <summary>The answer came from an address other than the API's, for example after a redirect.</summary>
    ForeignAddress = 6,

    /// <summary>An action the platform started ended in an error or in a state the plugin does not know.</summary>
    ActionFailed = 7,

    /// <summary>An action the platform started was still running after the last read.</summary>
    ActionTimedOut = 8,

    /// <summary>
    /// The server is being created, started, stopped, moved, rebuilt or deleted, or its state is unknown.
    /// </summary>
    ServerBusy = 9,

    /// <summary>The platform could not be reached: the connection failed or broke while the answer was read.</summary>
    Unreachable = 10,

    /// <summary>The platform did not answer within the time the host's client allows.</summary>
    TimedOut = 11,
}
