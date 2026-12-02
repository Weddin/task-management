using MassTransit;
using Microsoft.Extensions.Logging;
using TaskManagement.Core.Entities;
using TaskManagement.Eventing.Contracts;

namespace TaskManagement.Eventing.Consumers;

/// <summary>
/// Consumer that logs every task lifecycle event it receives from the queue.
/// This is the "listener service" required by the specification, hosted either inside
/// the API process (synchronous path) or in the standalone listener worker (asynchronous path).
/// </summary>
public sealed class TaskChangedEventConsumer : IConsumer<TaskChangedEvent>
{
    private readonly ILogger<TaskChangedEventConsumer> _logger;

    /// <summary>
    /// Initializes the consumer.
    /// </summary>
    /// <param name="logger">Logger that receives the event records.</param>
    public TaskChangedEventConsumer(ILogger<TaskChangedEventConsumer> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Handles one task lifecycle event.
    /// </summary>
    /// <param name="context">MassTransit consume context.</param>
    public Task Consume(ConsumeContext<TaskChangedEvent> context)
    {
        var domainEvent = context.Message;

        _logger.LogInformation(
            "Task event {ChangeType}: TaskId={TaskId} UserId={UserId} Title=\"{Title}\" " +
            "Status={StatusChange} CreatedAt={CreatedAt:O} UpdatedAt={UpdatedAt:O} " +
            "EventId={EventId} OccurredAt={OccurredAt:O}",
            domainEvent.ChangeType,
            domainEvent.TaskId,
            domainEvent.UserId,
            domainEvent.Title,
            TaskStatusNames.DescribeChange(domainEvent.PreviousStatus, domainEvent.Status),
            domainEvent.CreatedAt,
            domainEvent.UpdatedAt,
            domainEvent.EventId,
            domainEvent.OccurredAt);

        return Task.CompletedTask;
    }

    /// <summary>
    /// Reports an invalid status value carried by the event instead of failing silently.
    /// </summary>
    /// <param name="status">Raw status value.</param>
    /// <returns>Parsed status, or <see cref="TaskItemStatus.New"/> when unparseable.</returns>
    public static TaskItemStatus ParseStatus(string status)
        => Enum.TryParse<TaskItemStatus>(status, ignoreCase: true, out var parsed) ? parsed : TaskItemStatus.New;
}
