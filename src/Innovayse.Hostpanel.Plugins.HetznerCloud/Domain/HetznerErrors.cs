using System.Net;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>
/// Decides what an error answer of Hetzner Cloud means. The decision uses the HTTP status and the platform's short
/// error <c>code</c> only, never its message text: the message can echo what the caller sent (a server name, an image),
/// and a refusal read from such text could be forged by choosing the name. An answer that is not one of the clear,
/// final refusals below is not classified, and the caller throws, so the host retries.
/// </summary>
public static class HetznerErrors
{
    /// <summary>The code of an answer for a resource the platform does not hold.</summary>
    public const string NotFoundCode = "not_found";

    /// <summary>The code of an answer for a token the platform does not accept.</summary>
    public const string UnauthorizedCode = "unauthorized";

    /// <summary>The code of an answer for a token that may not do the call.</summary>
    public const string ForbiddenCode = "forbidden";

    /// <summary>The code of an answer for a project that is at one of its limits.</summary>
    public const string LimitCode = "resource_limit_exceeded";

    /// <summary>
    /// The code of an answer for a value that must be unique, for example a server name that is taken.
    /// </summary>
    public const string UniquenessCode = "uniqueness_error";

    /// <summary>The code of an answer for a resource that is protected against the change.</summary>
    public const string ProtectedCode = "protected";

    /// <summary>The most characters of an error code the plugin repeats in an exception message.</summary>
    public const int MaxCodeLength = 64;

    /// <summary>The HTTP status of an answer for a missing resource.</summary>
    private const int NotFoundStatus = (int)HttpStatusCode.NotFound;

    /// <summary>The HTTP status of an answer for a token the platform does not accept.</summary>
    private const int UnauthorizedStatus = (int)HttpStatusCode.Unauthorized;

    /// <summary>The HTTP status of an answer for a token that may not do the call, or a limit or protection.</summary>
    private const int ForbiddenStatus = (int)HttpStatusCode.Forbidden;

    /// <summary>The HTTP status of an answer for a value that is taken.</summary>
    private const int ConflictStatus = (int)HttpStatusCode.Conflict;

    /// <summary>The HTTP status the platform also uses for a value that is taken.</summary>
    private const int UnprocessableStatus = (int)HttpStatusCode.UnprocessableEntity;

    /// <summary>The HTTP status of an answer for too many requests.</summary>
    private const int RateLimitedStatus = (int)HttpStatusCode.TooManyRequests;

    /// <summary>The HTTP status of an answer for a server that another action holds.</summary>
    private const int LockedStatus = (int)HttpStatusCode.Locked;

    /// <summary>The lowest HTTP status of an answer for a fault of the platform.</summary>
    private const int ServerErrorStatus = (int)HttpStatusCode.InternalServerError;

    /// <summary>Decides whether an error answer is one of the clear, final refusals.</summary>
    /// <param name="httpStatus">The HTTP status of the answer.</param>
    /// <param name="code">
    /// The <c>error.code</c> member of the answer, or <see langword="null"/> when the answer has none (for example an
    /// answer of a proxy).
    /// </param>
    /// <returns>
    /// The failure, or <see langword="null"/> when the answer is transient or unknown and the caller must throw.
    /// </returns>
    public static HetznerFailure? Classify(int httpStatus, string? code)
    {
        return (httpStatus, code) switch
        {
            (NotFoundStatus, NotFoundCode) => HetznerFailure.NotFound,
            (UnauthorizedStatus, UnauthorizedCode) => HetznerFailure.AccessDenied,
            (ForbiddenStatus, ForbiddenCode) => HetznerFailure.AccessDenied,
            (ForbiddenStatus, LimitCode) => HetznerFailure.LimitReached,
            (ConflictStatus or UnprocessableStatus, UniquenessCode) => HetznerFailure.NameTaken,
            (ForbiddenStatus, ProtectedCode) => HetznerFailure.Protected,
            _ => null,
        };
    }

    /// <summary>
    /// Names the kind of problem an error answer is that <see cref="Classify"/> did not take for a clear refusal. The
    /// kind comes from the HTTP status alone.
    /// </summary>
    /// <param name="httpStatus">The HTTP status of the answer.</param>
    /// <returns>
    /// <see cref="HetznerApiProblem.RateLimited"/> for 429, <see cref="HetznerApiProblem.Locked"/> for 423,
    /// <see cref="HetznerApiProblem.ServerError"/> for 500 and above, otherwise
    /// <see cref="HetznerApiProblem.Unexpected"/>.
    /// </returns>
    public static HetznerApiProblem ProblemOf(int httpStatus)
    {
        return httpStatus switch
        {
            RateLimitedStatus => HetznerApiProblem.RateLimited,
            LockedStatus => HetznerApiProblem.Locked,
            >= ServerErrorStatus => HetznerApiProblem.ServerError,
            _ => HetznerApiProblem.Unexpected,
        };
    }

    /// <summary>
    /// Returns an error code only when it is the short, lower case identifier Hetzner Cloud uses, so a message never
    /// repeats arbitrary text.
    /// </summary>
    /// <param name="code">The code as the answer carried it.</param>
    /// <returns>The code, or <see langword="null"/> when it is missing or not an identifier.</returns>
    public static string? SafeCode(string? code)
    {
        if (string.IsNullOrEmpty(code) || code.Length > MaxCodeLength)
        {
            return null;
        }

        return code.All(character => character is (>= 'a' and <= 'z') or '_') ? code : null;
    }
}
