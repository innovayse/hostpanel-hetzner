using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;

/// <summary>
/// How Hetzner Cloud answered a call that returns nothing: it did it, or it gave a clear, final refusal.
/// </summary>
/// <param name="Failure">Why the platform refused, or <see langword="null"/> when the call succeeded.</param>
public sealed record HetznerResult(HetznerFailure? Failure)
{
    /// <summary>Builds the answer for a call that succeeded.</summary>
    /// <returns>A result without a failure.</returns>
    public static HetznerResult Accept()
    {
        return new HetznerResult((HetznerFailure?)null);
    }

    /// <summary>Builds the answer for a refused call.</summary>
    /// <param name="failure">Why the platform refused.</param>
    /// <returns>A result carrying the failure.</returns>
    public static HetznerResult Fail(HetznerFailure failure)
    {
        return new HetznerResult(failure);
    }
}
