using Microsoft.Extensions.Logging;
using TaskManagement.Eventing.Contracts;

namespace TaskManagement.Eventing.Observability;

/// <summary>
/// Writes one task change event to the log in one shape, whichever transport delivered it. The transport
/// is part of the record, so a queue event and a synchronously pushed event are distinguishable in the
/// same file, and the event identifier lets the reader recognise one change carried by two transports.
/// </summary>
public static class TaskEventLog
{
    /// <summary>Transport name of an event read from the RabbitMQ event queue.</summary>
    public const string QueueSource = "queue";

    /// <summary>Transport name of an event the API handed to the listener over HTTP.</summary>
    public const string HttpSource = "http";

    private const string MessageTemplate =
        "Task event {ChangeType}: TaskId={TaskId} UserId={UserId} Title=\"{Title}\" " +
        "Status={StatusChange} CreatedAt={CreatedAt:O} UpdatedAt={UpdatedAt:O} " +
        "EventId={EventId} OccurredAt={OccurredAt:O} Source={Source}";

    /// <summary>
    /// Logs one task change event.
    /// </summary>
    /// <param name="logger">Logger that receives the record.</param>
    /// <param name="payload">Event as it was received.</param>
    /// <param name="source">
    /// Transport the event arrived over: <see cref="QueueSource"/> or <see cref="HttpSource"/>.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="logger"/> or <paramref name="payload"/> is <see langword="null"/>.</exception>
    public static void LogTaskEvent(this ILogger logger, TaskChangedEventPayload payload, string source)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(payload);

        logger.LogInformation(
            MessageTemplate,
            payload.ChangeType,
            payload.TaskId,
            payload.UserId,
            payload.Title,
            TaskStatusNames.DescribeChange(payload.PreviousStatus, payload.Status),
            payload.CreatedAt,
            payload.UpdatedAt,
            payload.EventId,
            payload.OccurredAt,
            source);
    }
}
