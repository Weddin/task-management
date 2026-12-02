using TaskManagement.Eventing.Contracts;

namespace TaskManagement.Eventing.Publishers;

/// <summary>
/// One transport of a task event. It exists so the same <see cref="TaskChangedEvent"/> instance can be
/// handed to several transports: a transport that builds the event itself would produce a different
/// <see cref="TaskChangedEvent.EventId"/> for one and the same change, and the listener could no longer
/// tell one change delivered twice from two changes.
/// </summary>
public interface ITaskEventTransport
{
    /// <summary>
    /// Sends an event that was already built by <see cref="TaskChangedEventFactory"/>.
    /// </summary>
    /// <param name="domainEvent">Event to deliver.</param>
    /// <param name="cancellationToken">Cancellation token of the operation that produced the event.</param>
    Task PublishAsync(TaskChangedEvent domainEvent, CancellationToken cancellationToken = default);
}
