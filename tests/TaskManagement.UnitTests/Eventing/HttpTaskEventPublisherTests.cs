using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using TaskManagement.Core.Entities;
using TaskManagement.Eventing.Contracts;
using TaskManagement.Eventing.Publishers;

namespace TaskManagement.UnitTests.Eventing;

/// <summary>
/// Tests for the synchronous transport: the API hands the event to the listener over HTTP. What is on trial
/// is the contract the listener binds, and the fact that a listener that does not answer never turns a
/// stored task change into a failed request.
/// </summary>
public class HttpTaskEventPublisherTests
{
    private static readonly Guid TaskId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid OwnerId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    /// <summary>
    /// HTTP handler that records the request it was given and answers with a canned outcome.
    /// </summary>
    private sealed class RecordingHttpHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

        public RecordingHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
        {
            _respond = respond;
        }

        public HttpRequestMessage? Request { get; private set; }

        public string? RequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            Request = request;
            RequestBody = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            return _respond(request);
        }
    }

    private static HttpClient BuildClient(RecordingHttpHandler handler) =>
        new(handler) { BaseAddress = new Uri("http://localhost:8081") };

    private static HttpTaskEventPublisher BuildPublisher(HttpClient httpClient)
    {
        var httpClientFactory = new Mock<IHttpClientFactory>();
        httpClientFactory
            .Setup(factory => factory.CreateClient(HttpTaskEventPublisher.ClientName))
            .Returns(httpClient);

        return new HttpTaskEventPublisher(
            httpClientFactory.Object,
            new Mock<ILogger<HttpTaskEventPublisher>>().Object);
    }

    private static TaskChangedEvent BuildEvent()
    {
        var task = new TaskItem(OwnerId, "Transport title", "Transport description");

        return TaskChangedEventFactory.Create(
            task,
            TaskItemStatus.New,
            TaskChangedEvent.UpdatedType);
    }

    private static HttpResponseMessage Ok(HttpRequestMessage request) =>
        new(HttpStatusCode.Accepted) { RequestMessage = request };

    [Fact]
    public async Task PublishAsync_PostsTheEventToTheListenerMethod()
    {
        var handler = new RecordingHttpHandler(Ok);
        var domainEvent = BuildEvent();

        using var httpClient = BuildClient(handler);
        await BuildPublisher(httpClient).PublishAsync(domainEvent);

        handler.Request.Should().NotBeNull();
        handler.Request!.Method.Should().Be(HttpMethod.Post);
        handler.Request!.RequestUri!.AbsolutePath.Should().Be(HttpTaskEventPublisher.EventPath);
        // The media type is what the listener routes on; the charset the HTTP client adds is its own business.
        handler.Request!.Content!.Headers.ContentType?.MediaType.Should().Be("application/json");
    }

    [Fact]
    public async Task PublishAsync_SendsTheEventInTheSameShapeTheQueueCarries()
    {
        var handler = new RecordingHttpHandler(Ok);
        var domainEvent = BuildEvent();

        using var httpClient = BuildClient(handler);
        await BuildPublisher(httpClient).PublishAsync(domainEvent);

        // The listener binds this body into its own payload type, so the property names it reads have to
        // be the names of the published contract, not the names of the .NET properties.
        using var document = JsonDocument.Parse(handler.RequestBody!);
        var root = document.RootElement;

        root.GetProperty("changeType").GetString().Should().Be(TaskChangedEvent.UpdatedType);
        root.GetProperty("taskId").GetGuid().Should().Be(domainEvent.TaskId);
        root.GetProperty("userId").GetGuid().Should().Be(OwnerId);
        root.GetProperty("status").GetString().Should().Be(TaskStatusNames.Of(TaskItemStatus.New));
        root.GetProperty("previousStatus").GetString().Should().Be(TaskStatusNames.Of(TaskItemStatus.New));
        root.GetProperty("eventId").GetGuid().Should().Be(domainEvent.EventId);
    }

    [Fact]
    public async Task PublishAsync_ListenerRejectsTheEvent_KeepsTheTaskChangeCommitted()
    {
        var handler = new RecordingHttpHandler(request =>
            new HttpResponseMessage(HttpStatusCode.InternalServerError) { RequestMessage = request });

        using var httpClient = BuildClient(handler);

        var act = () => BuildPublisher(httpClient).PublishAsync(BuildEvent());

        // The change is already stored when the notification happens: a listener that refuses the event
        // must not reach the client as an error of its own request.
        await act.Should().NotThrowAsync();
        handler.Request.Should().NotBeNull();
    }

    [Fact]
    public async Task PublishAsync_ListenerIsUnreachable_KeepsTheTaskChangeCommitted()
    {
        var handler = new RecordingHttpHandler(_ =>
            throw new HttpRequestException("The task event listener is not reachable."));

        using var httpClient = BuildClient(handler);

        var act = () => BuildPublisher(httpClient).PublishAsync(BuildEvent());

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task PublishAsync_CallerCancelsTheOperation_StopsWithoutNotifyingAnybody()
    {
        var handler = new RecordingHttpHandler(Ok);
        using var cancellationTokenSource = new CancellationTokenSource();

        using var httpClient = BuildClient(handler);
        var publisher = BuildPublisher(httpClient);

        await cancellationTokenSource.CancelAsync();

        var act = () => publisher.PublishAsync(BuildEvent(), cancellationTokenSource.Token);

        // A cancelled request has no client to notify any more, so the cancellation is passed on.
        await act.Should().ThrowAsync<OperationCanceledException>();
        handler.Request.Should().BeNull();
    }

    [Fact]
    public void Constructor_RejectsAMissingCollaborator()
    {
        var httpClientFactory = new Mock<IHttpClientFactory>();
        var logger = new Mock<ILogger<HttpTaskEventPublisher>>();

        var withFactory = () => new HttpTaskEventPublisher(null!, logger.Object);
        var withLogger = () => new HttpTaskEventPublisher(httpClientFactory.Object, null!);

        withFactory.Should().Throw<ArgumentNullException>();
        withLogger.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task PublishCreatedAsync_ReportsNoPreviousStatus()
    {
        var handler = new RecordingHttpHandler(Ok);
        var task = new TaskItem(OwnerId, "Created title", "Created description");

        using var httpClient = BuildClient(handler);
        await BuildPublisher(httpClient).PublishCreatedAsync(task);

        using var document = JsonDocument.Parse(handler.RequestBody!);
        var root = document.RootElement;

        root.GetProperty("changeType").GetString().Should().Be(TaskChangedEvent.CreatedType);

        // A created task has no earlier status, and the listener must not see a status invented for it.
        root.GetProperty("previousStatus").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task PublishUpdatedAsync_ReportsTheStatusTheTaskCameFrom()
    {
        var handler = new RecordingHttpHandler(Ok);
        var task = new TaskItem(OwnerId, "Renamed title", "Renamed description");
        task.ChangeStatus(TaskItemStatus.InProgress);

        using var httpClient = BuildClient(handler);
        await BuildPublisher(httpClient).PublishUpdatedAsync(task, TaskItemStatus.New);

        using var document = JsonDocument.Parse(handler.RequestBody!);
        var root = document.RootElement;

        root.GetProperty("changeType").GetString().Should().Be(TaskChangedEvent.UpdatedType);
        root.GetProperty("previousStatus").GetString().Should().Be(TaskStatusNames.Of(TaskItemStatus.New));
        root.GetProperty("status").GetString().Should().Be(TaskStatusNames.Of(TaskItemStatus.InProgress));
    }
}
