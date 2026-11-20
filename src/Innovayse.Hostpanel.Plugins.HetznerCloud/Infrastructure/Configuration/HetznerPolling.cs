namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;

/// <summary>
/// How long the plugin waits for an action of Hetzner Cloud, and the window the usage is read over. A call reads a
/// running action at most <see cref="MaxAttempts"/> times and pauses <see cref="IntervalSeconds"/> seconds before each
/// read, so it waits up to ninety seconds in pauses plus the time the reads themselves take; an action that is still
/// running then is thrown, so the host retries instead of a worker waiting for ever.
/// </summary>
public static class HetznerPolling
{
    /// <summary>The seconds between two reads of a running action.</summary>
    public const int IntervalSeconds = 2;

    /// <summary>The most times a running action is read again before the wait is given up.</summary>
    public const int MaxAttempts = 45;

    /// <summary>The length of the window the usage figures are read over, in minutes.</summary>
    public const int MetricsWindowMinutes = 5;

    /// <summary>Gets the pause between two reads of a running action.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(IntervalSeconds);

    /// <summary>Gets the window the usage figures are read over.</summary>
    public static readonly TimeSpan MetricsWindow = TimeSpan.FromMinutes(MetricsWindowMinutes);
}
