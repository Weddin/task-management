using MassTransit;
using TaskManagement.Core.Abstractions;
using TaskManagement.Core.Entities;
using TaskManagement.Eventing.Contracts;

namespace TaskManagement.Eventing.Publishers;

/// <summary>
/// Publishes task lifecycle events to the configured broker (RabbitMQ by default). This is the
/// asynchronous transport: it reports a broker problem to the caller, because an event the broker did
/// not accept was not delivered to anybody.
/// </summary>
public sealed class MassTransitTaskEventPublisher : ITaskEventPublisher, ITaskEventTransport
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
        => PublishTaskAsync(task, previousStatus: null, TaskChangedEvent.CreatedType, cancellationToken);

    /// <inheritdoc />
    public Task PublishUpdatedAsync(TaskItem task, TaskItemStatus previousStatus, CancellationToken cancellationToken = default)
        => PublishTaskAsync(task, previousStatus, TaskChangedEvent.UpdatedType, cancellationToken);

    /// <inheritdoc />
    public Task PublishDeletedAsync(TaskItem task, CancellationToken cancellationToken = default)
        => PublishTaskAsync(task, previousStatus: null, TaskChangedEvent.DeletedType, cancellationToken);

    /// <inheritdoc />
    public Task PublishAsync(TaskChangedEvent domainEvent, CancellationToken cancellationToken = default)
        => _publishEndpoint.Publish(domainEvent, cancellationToken);

    private Task PublishTaskAsync(TaskItem task, TaskItemStatus? previousStatus, string changeType, CancellationToken cancellationToken)
        => PublishAsync(TaskChangedEventFactory.Create(task, previousStatus, changeType), cancellationToken);
}
