using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using TaskManagement.Core.Entities;
using TaskManagement.Eventing.Contracts;
using TaskManagement.Eventing.Publishers;

namespace TaskManagement.UnitTests.Eventing;

/// <summary>
/// Tests for the delivery of one task event over both transports of the specification. The behavior under
/// test is the order of the two transports: the synchronous notification runs first and never fails the
/// operation, the queue publish runs last and keeps its own failure semantics.
/// </summary>
public class CompositeTaskEventPublisherTests
{
    private static readonly Guid TaskId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid OwnerId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    /// <summary>
    /// Transport double that records the events it received and the order the transports were asked to work.
    /// </summary>
    private sealed class RecordingTransport : ITaskEventTransport
    {
        private readonly List<TaskChangedEvent> _received = new();
        private readonly Func<Task>? _failure;

        public RecordingTransport(string name, List<string> callOrder, Func<Task>? failure = null)
        {
            Name = name;
            CallOrder = callOrder;
            _failure = failure;
        }

        public string Name { get; }

        public List<string> CallOrder { get; }

        public IReadOnlyList<TaskChangedEvent> Received => _received;

        public Task PublishAsync(TaskChangedEvent domainEvent, CancellationToken cancellationToken = default)
        {
            CallOrder.Add(Name);
            _received.Add(domainEvent);

            return _failure is null ? Task.CompletedTask : _failure();
        }
    }

    /// <summary>
    /// HTTP handler of a listener that is not reachable.
    /// </summary>
    private sealed class UnreachableHttpHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => throw new HttpRequestException("The task event listener is not reachable.");
    }

    private static HttpTaskEventPublisher BuildListenerNotifier()
    {
        var httpClientFactory = new Mock<IHttpClientFactory>();
        httpClientFactory
            .Setup(factory => factory.CreateClient(HttpTaskEventPublisher.ClientName))
            .Returns(new HttpClient(new UnreachableHttpHandler())
            {
                BaseAddress = new Uri("http://localhost:8081")
            });

        return new HttpTaskEventPublisher(
            httpClientFactory.Object,
            new Mock<ILogger<HttpTaskEventPublisher>>().Object);
    }

    [Fact]
    public async Task PublishCreatedAsync_DeliversOneAndTheSameEventOverBothTransports()
    {
        var callOrder = new List<string>();
        var listener = new RecordingTransport("listener", callOrder);
        var queue = new RecordingTransport("queue", callOrder);
        var publisher = new CompositeTaskEventPublisher(listener, queue);
        var task = new TaskItem(OwnerId, "Composite title", "Composite description");

        await publisher.PublishCreatedAsync(task);

        // Both transports carry the same identifier, which is what makes one change recognisable in the log
        // of a listener that receives it twice.
        listener.Received.Should().HaveCount(1);
        queue.Received.Should().HaveCount(1);
        queue.Received[0].Should().BeSameAs(listener.Received[0]);
        queue.Received[0].EventId.Should().Be(listener.Received[0].EventId);
        queue.Received[0].TaskId.Should().Be(task.Id);

        // The order is the point: a broker outage may not stop the synchronous notification, so the queue
        // runs last.
        callOrder.Should().Equal("listener", "queue");
    }

    [Fact]
    public async Task PublishUpdatedAsync_QueuePublishFails_ListenerWasNotifiedAndTheCallerIsTold()
    {
        var callOrder = new List<string>();
        var listener = new RecordingTransport("listener", callOrder);
        var queue = new RecordingTransport(
            "queue",
            callOrder,
            () => throw new InvalidOperationException("The broker refused the event."));
        var publisher = new CompositeTaskEventPublisher(listener, queue);

        var task = new TaskItem(OwnerId, "Composite title", "Composite description");
        task.ChangeStatus(TaskItemStatus.InProgress);

        var act = () => publisher.PublishUpdatedAsync(task, TaskItemStatus.New);

        // The queue keeps the semantics it has always had: an event the broker refused is a publication
        // failure the caller of the API learns about.
        await act.Should().ThrowAsync<InvalidOperationException>();
        listener.Received.Should().HaveCount(1);
        listener.Received[0].ChangeType.Should().Be(TaskChangedEvent.UpdatedType);
        listener.Received[0].PreviousStatus.Should().Be(TaskStatusNames.Of(TaskItemStatus.New));
        listener.Received[0].Status.Should().Be(TaskStatusNames.Of(TaskItemStatus.InProgress));
    }

    [Fact]
    public async Task PublishCreatedAsync_ListenerIsUnreachable_QueueStillReceivesTheEvent()
    {
        var callOrder = new List<string>();
        var queue = new RecordingTransport("queue", callOrder);
        var publisher = new CompositeTaskEventPublisher(BuildListenerNotifier(), queue);
        var task = new TaskItem(OwnerId, "Composite title", "Composite description");

        await publisher.PublishCreatedAsync(task);

        // An unreachable listener is a warning in the log of the API, not a reason to drop the event the
        // rest of the system reads from the queue.
        queue.Received.Should().HaveCount(1);
        queue.Received[0].ChangeType.Should().Be(TaskChangedEvent.CreatedType);
        queue.Received[0].PreviousStatus.Should().BeNull();
    }

    [Fact]
    public async Task PublishDeletedAsync_ReportsTheStatusTheTaskHadInItsOwnField()
    {
        var callOrder = new List<string>();
        var listener = new RecordingTransport("listener", callOrder);
        var queue = new RecordingTransport("queue", callOrder);
        var publisher = new CompositeTaskEventPublisher(listener, queue);

        var task = new TaskItem(OwnerId, "Composite title", "Composite description");
        task.ChangeStatus(TaskItemStatus.InProgress);

        await publisher.PublishDeletedAsync(task);

        // Deletion has no status to move to, so the status the task had travels in Status and no
        // transition is invented next to it.
        queue.Received[0].ChangeType.Should().Be(TaskChangedEvent.DeletedType);
        queue.Received[0].Status.Should().Be(TaskStatusNames.Of(TaskItemStatus.InProgress));
        queue.Received[0].PreviousStatus.Should().BeNull();
    }
}
