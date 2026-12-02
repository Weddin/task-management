using MassTransit;
using TaskManagement.Core.Abstractions;
using TaskManagement.Core.Entities;
using TaskManagement.Eventing.Contracts;

namespace TaskManagement.Eventing.Publishers;

/// <summary>
/// Publishes task lifecycle events to the configured broker (RabbitMQ by default).
/// </summary>
public sealed class MassTransitTaskEventPublisher : ITaskEventPublisher
{
    private readonly IPublishEndpoint _publishEndpoint;

    /// <summary>
    /// Initializes the publisher.
    /// </summary>
    /// <param name="publishEndpoint">MassTransit publish endpoint, scoped per request.</param>
    public MassTransitTaskEventPublisher(IPublishEndpoint publishEndpoint)
    {
        _publishEndpoint = publishEndpoint;
    }

    /// <inheritdoc />
    public Task PublishCreatedAsync(TaskItem task, CancellationToken cancellationToken = default)
        => PublishAsync(task, previousStatus: null, TaskChangedEvent.CreatedType, cancellationToken);

    /// <inheritdoc />
    public Task PublishUpdatedAsync(TaskItem task, TaskItemStatus previousStatus, CancellationToken cancellationToken = default)
        => PublishAsync(task, previousStatus, TaskChangedEvent.UpdatedType, cancellationToken);

    /// <inheritdoc />
    public Task PublishDeletedAsync(TaskItem task, CancellationToken cancellationToken = default)
        => PublishAsync(task, previousStatus: null, TaskChangedEvent.DeletedType, cancellationToken);

    private Task PublishAsync(TaskItem task, TaskItemStatus? previousStatus, string changeType, CancellationToken cancellationToken)
    {
        var domainEvent = new TaskChangedEvent
        {
            ChangeType = changeType,
            TaskId = task.Id,
            UserId = task.UserId,
            Title = task.Title,
            Description = task.Description,

            // The contract carries the status name, not the numeric value of the enum: MassTransit
            // serializes a .NET enum as a number by default, which a plain JSON consumer cannot read.
            Status = TaskStatusNames.Of(task.Status),

            // Only an update has a status to come from. Create has no earlier status, and delete
            // reports the status the task had, so neither event invents a transition.
            PreviousStatus = previousStatus is null
                ? null
                : TaskStatusNames.Of(previousStatus.Value),
            CreatedAt = task.CreatedAt,
            UpdatedAt = task.UpdatedAt
        };

        return _publishEndpoint.Publish(domainEvent, cancellationToken);
    }
}
