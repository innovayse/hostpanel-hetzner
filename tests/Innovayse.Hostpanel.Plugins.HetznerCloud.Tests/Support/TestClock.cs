using Microsoft.Extensions.Time.Testing;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Tests.Support;

/// <summary>
/// A fake clock that stands still until it is advanced. By default every pause the plugin asks for is advanced at once,
/// by the length of the pause, so a wait between two reads of an action takes no real time; a test that wants to step
/// the clock itself through <see cref="FakeTimeProvider.Advance"/> turns that off. It counts the pauses, which is how
/// many times the plugin waited.
/// </summary>
internal sealed class TestClock : FakeTimeProvider
{
    /// <summary>How many pauses were asked for; read and written from more than one thread.</summary>
    private int _pauses;

    /// <summary>Initializes the clock.</summary>
    /// <param name="now">The moment the clock shows.</param>
    public TestClock(DateTimeOffset now)
        : base(now)
    {
    }

    /// <summary>Gets how many timers, that is how many pauses, the plugin asked for.</summary>
    public int Pauses => Volatile.Read(ref _pauses);

    /// <summary>
    /// Gets or sets whether a pause is advanced at once; <see langword="false"/> leaves it to the test.
    /// </summary>
    public bool AdvanceAtOnce { get; set; } = true;

    /// <inheritdoc/>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        Interlocked.Increment(ref _pauses);
        if (AdvanceAtOnce)
        {
            // Another thread, so the timer is registered with the caller before it fires.
            _ = Task.Run(() => Advance(dueTime));
        }

        return timer;
    }
}
