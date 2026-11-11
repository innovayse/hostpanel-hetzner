namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;

/// <summary>
/// How long the plugin waits for an action of Hetzner Cloud. A call is bounded to <see cref="MaxAttempts"/> reads
/// <see cref="IntervalSeconds"/> seconds apart, about ninety seconds in all; an action that is still running then is
/// thrown,
/// so the host retries instead of a worker waiting for ever.
/// </summary>
public static class HetznerPolling
{
    /// <summary>The seconds between two reads of a running action.</summary>
    public const int IntervalSeconds = 2;

    /// <summary>The most times a running action is read again before the wait is given up.</summary>
    public const int MaxAttempts = 45;

    /// <summary>Gets the pause between two reads of a running action.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(IntervalSeconds);
}
