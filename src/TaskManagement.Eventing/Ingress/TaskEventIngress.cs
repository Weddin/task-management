using Microsoft.Extensions.Logging;
using TaskManagement.Eventing.Contracts;
using TaskManagement.Eventing.Observability;

namespace TaskManagement.Eventing.Ingress;

/// <summary>
/// Accepts task change events handed to the listener over HTTP and records them in the log. It is the
/// synchronous counterpart of the queue consumers: the event arrives because the service that changed the
/// task called this one, and it is recorded with the same helper the queue consumers use, so one event
/// looks the same in the log whichever way it arrived.
/// </summary>
public sealed class TaskEventIngress
{
    private readonly ILogger<TaskEventIngress> _logger;

    /// <summary>
    /// Initializes the ingress.
    /// </summary>
    /// <param name="logger">Logger that records the accepted events.</param>
    /// <exception cref="ArgumentNullException"><paramref name="logger"/> is <see langword="null"/>.</exception>
    public TaskEventIngress(ILogger<TaskEventIngress> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);

        _logger = logger;
    }

    /// <summary>
    /// Records one event received over HTTP.
    /// </summary>
    /// <param name="payload">Event as it arrived.</param>
    /// <param name="problem">Reason the event was refused, when it was refused.</param>
    /// <returns><see langword="true"/> when the event was recorded.</returns>
    public bool TryAccept(TaskChangedEventPayload payload, out string problem)
    {
        ArgumentNullException.ThrowIfNull(payload);

        if (!TaskEventRules.IsRecordable(payload, out problem))
        {
            _logger.LogWarning(
                "Refused a task event received over {Source}: {Problem}",
                TaskEventLog.HttpSource,
                problem);

            return false;
        }

        _logger.LogTaskEvent(payload, TaskEventLog.HttpSource);

        return true;
    }
}
