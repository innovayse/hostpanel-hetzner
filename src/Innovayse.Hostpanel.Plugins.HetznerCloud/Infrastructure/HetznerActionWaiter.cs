using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Enums;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure.Dtos;

namespace Innovayse.Hostpanel.Plugins.HetznerCloud.Infrastructure;

/// <summary>
/// Waits for an action of Hetzner Cloud to end. It pauses <see cref="HetznerPolling.IntervalSeconds"/> seconds before
/// each read of the action, at most <see cref="HetznerPolling.MaxAttempts"/> times. An action that failed, ended in a
/// state the plugin does not know, or is still running after the last read is thrown, because what it left behind is
/// not known and the host retries the operation, which is safe because every operation is idempotent.
/// </summary>
internal sealed class HetznerActionWaiter
{
    /// <summary>Reads the actions.</summary>
    private readonly HetznerSender _sender;

    /// <summary>The clock the pauses between two reads are measured on, so a test does not wait.</summary>
    private readonly TimeProvider _time;

    /// <summary>Initializes the waiter.</summary>
    /// <param name="sender">Reads the actions.</param>
    /// <param name="time">The clock the pauses are measured on.</param>
    public HetznerActionWaiter(HetznerSender sender, TimeProvider time)
    {
        _sender = sender;
        _time = time;
    }

    /// <summary>Waits until an action ended successfully.</summary>
    /// <param name="action">The action as the call that started it answered it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the action succeeded.</returns>
    /// <exception cref="HetznerApiException">
    /// The action failed, ended in an unknown state, could not be read, or did not finish in time.
    /// </exception>
    public async Task WaitAsync(HetznerActionWire action, CancellationToken ct)
    {
        var current = action;
        for (var attempt = 0; ; attempt++)
        {
            switch (HetznerActionStates.Parse(current.Status))
            {
                case HetznerActionState.Success:
                    return;
                case HetznerActionState.Running:
                    break;
                default:
                {
                    // An action that ended in error and one in a state the plugin does not know are one case: what
                    // either left behind is unknown, so both are thrown.
                    var code = HetznerErrors.SafeCode(current.Error?.Code);
                    var problem = code is null ? "the action failed" : $"the action failed ({code})";
                    throw new HetznerApiException(HetznerApiProblem.ActionFailed, HetznerOperations.GetAction, problem);
                }
            }

            if (attempt >= HetznerPolling.MaxAttempts)
            {
                throw new HetznerApiException(
                    HetznerApiProblem.ActionTimedOut,
                    HetznerOperations.GetAction,
                    "the action did not finish in time");
            }

            await Task.Delay(HetznerPolling.Interval, _time, ct);
            var reply = await _sender.SendAsync<HetznerCommandReplyWire>(
                HetznerCall.Get(HetznerOperations.GetAction, HetznerPaths.Action(action.Id), []),
                ct);
            if (reply.Failure is not null)
            {
                throw new HetznerApiException(
                    HetznerApiProblem.Unexpected,
                    HetznerOperations.GetAction,
                    "the action could not be read");
            }

            current = reply.Value.Action
                ?? throw new HetznerApiException(
                    HetznerApiProblem.InvalidAnswer,
                    HetznerOperations.GetAction,
                    "the answer holds no action");
        }
    }
}
