using TaskManagement.Core.Abstractions;
using TaskManagement.Core.Entities;
using TaskManagement.Eventing.Contracts;

namespace TaskManagement.Eventing.Publishers;

/// <summary>
/// Delivers one task event over both transports of the specification: the synchronous notification of the
/// listener service and the asynchronous event queue. It builds the event once, so both transports carry
/// the same <see cref="TaskChangedEvent.EventId"/> and the listener can recognise one change that
/// arrived twice.
/// </summary>
/// <remarks>
/// The order is deliberate. The synchronous notification comes first because it never fails the operation:
/// had the queue publish run first, a broker outage would have aborted this method before the listener
/// was ever reached, and the synchronous path would stop working exactly when the asynchronous one fails.
/// The queue publish runs last and keeps its own semantics: an event the broker refused is reported to
/// the caller as a publication failure.
/// </remarks>
public sealed class CompositeTaskEventPublisher : ITaskEventPublisher
{
    private readonly ITaskEventTransport _listenerNotifier;
    private readonly ITaskEventTransport _queuePublisher;

    /// <summary>
    /// Initializes the publisher.
    /// </summary>
    /// <param name="listenerNotifier">Transport that notifies the listener service over HTTP.</param>
    /// <param name="queuePublisher">Transport that publishes to the event queue.</param>
    /// <exception cref="ArgumentNullException">A collaborator is <see langword="null"/>.</exception>
    public CompositeTaskEventPublisher(
        ITaskEventTransport listenerNotifier,
        ITaskEventTransport queuePublisher)
    {
        ArgumentNullException.ThrowIfNull(listenerNotifier);
        ArgumentNullException.ThrowIfNull(queuePublisher);

        _listenerNotifier = listenerNotifier;
        _queuePublisher = queuePublisher;
    }

    /// <inheritdoc />
    public async Task PublishCreatedAsync(TaskItem task, CancellationToken cancellationToken = default)
        => await PublishAsync(TaskChangedEventFactory.Create(task, previousStatus: null, TaskChangedEvent.CreatedType), cancellationToken);

    /// <inheritdoc />
    public async Task PublishUpdatedAsync(TaskItem task, TaskItemStatus previousStatus, CancellationToken cancellationToken = default)
        => await PublishAsync(TaskChangedEventFactory.Create(task, previousStatus, TaskChangedEvent.UpdatedType), cancellationToken);

    /// <inheritdoc />
    public async Task PublishDeletedAsync(TaskItem task, CancellationToken cancellationToken = default)
        => await PublishAsync(TaskChangedEventFactory.Create(task, previousStatus: null, TaskChangedEvent.DeletedType), cancellationToken);

    private async Task PublishAsync(TaskChangedEvent domainEvent, CancellationToken cancellationToken)
    {
        await _listenerNotifier.PublishAsync(domainEvent, cancellationToken);
        await _queuePublisher.PublishAsync(domainEvent, cancellationToken);
    }
}
