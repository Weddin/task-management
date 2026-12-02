using System.Net.Http.Json;
using FluentAssertions;
using TaskManagement.Core.DTOs;
using TaskManagement.Core.Entities;
using TaskManagement.IntegrationTests.Fixture;

namespace TaskManagement.IntegrationTests.Events;

/// <summary>
/// Checks that the API really puts task lifecycle events on the broker: a raw RabbitMQ consumer reads
/// the durable task event queue and asserts the event a preceding HTTP call must have produced. The
/// tests use no MassTransit and no Eventing code, which is what a consumer that is not part of this
/// solution sees.
/// </summary>
[Collection(IntegrationTestCollection.Name)]
public class TaskEventPublicationTests
{
    private static readonly TimeSpan EventWaitTimeout = TimeSpan.FromSeconds(15);

    private readonly IntegrationTestFixture _fixture;

    /// <summary>
    /// Initializes the tests with the shared fixture.
    /// </summary>
    /// <param name="fixture">Shared integration fixture.</param>
    public TaskEventPublicationTests(IntegrationTestFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task CreatingATaskPublishesATaskCreatedEventOnTheEventQueue()
    {
        await using var recorder = await _fixture.CreateEventRecorderAsync();
        using var client = _fixture.CreateHttpClient();

        var created = await CreateTaskAsync(client, "Event on create", "The API must publish this event");

        var message = await recorder.WaitForAsync(
            message => message.ReadGuid("taskId") == created.Id,
            EventWaitTimeout);

        message.Should().NotBeNull("no create event for task {0} arrived on the queue within {1}. Messages seen: {2}",
            created.Id, EventWaitTimeout, Describe(recorder));
        message!.ReadString("changeType").Should().Be("task.created");
    }

    [Fact]
    public async Task UpdatingATaskPublishesATaskUpdatedEventOnTheEventQueue()
    {
        await using var recorder = await _fixture.CreateEventRecorderAsync();
        using var client = _fixture.CreateHttpClient();

        var created = await CreateTaskAsync(client, "Event on update", "Updated below");

        using var updateResponse = await client.PutAsJsonAsync(
            $"/api/tasks/{created.Id}",
            new UpdateTaskRequest("Event on update", "Updated below", TaskItemStatus.InProgress, created.Version),
            TaskApiJson.Options);

        updateResponse.EnsureSuccessStatusCode();

        var message = await recorder.WaitForAsync(
            message => message.ReadGuid("taskId") == created.Id
                && message.ReadString("changeType") == "task.updated",
            EventWaitTimeout);

        message.Should().NotBeNull("no update event for task {0} arrived on the queue within {1}. Messages seen: {2}",
            created.Id, EventWaitTimeout, Describe(recorder));
    }

    [Fact]
    public async Task DeletingATaskPublishesATaskDeletedEventOnTheEventQueue()
    {
        await using var recorder = await _fixture.CreateEventRecorderAsync();
        using var client = _fixture.CreateHttpClient();

        var created = await CreateTaskAsync(client, "Event on delete", "Deleted below");

        using var deleteResponse = await client.DeleteAsync($"/api/tasks/{created.Id}");

        deleteResponse.EnsureSuccessStatusCode();

        var message = await recorder.WaitForAsync(
            message => message.ReadGuid("taskId") == created.Id
                && message.ReadString("changeType") == "task.deleted",
            EventWaitTimeout);

        message.Should().NotBeNull("no delete event for task {0} arrived on the queue within {1}. Messages seen: {2}",
            created.Id, EventWaitTimeout, Describe(recorder));

        ReadStatus(message!, "status").Should().Be(TaskItemStatus.New,
            "the deleted task was still new, so the event reports the status it had");
        message!.HasValue("previousStatus").Should().BeFalse(
            "deleting a task is not a status change, so the event must not invent a previous status");
    }

    [Fact]
    public async Task TheCreatedEventCarriesTheTaskContentOfTheContract()
    {
        await using var recorder = await _fixture.CreateEventRecorderAsync();
        using var client = _fixture.CreateHttpClient();

        var userId = Guid.NewGuid();

        var created = await CreateTaskAsync(client, userId, "Contract payload", "Fields the consumer relies on");

        var message = await recorder.WaitForAsync(
            message => message.ReadGuid("taskId") == created.Id,
            EventWaitTimeout);

        message.Should().NotBeNull("no event for task {0} arrived on the queue. Messages seen: {1}",
            created.Id, Describe(recorder));

        message!.ReadGuid("eventId").Should().NotBeEmpty();
        message.ReadString("changeType").Should().Be("task.created");
        message.ReadGuid("taskId").Should().Be(created.Id);
        message.ReadGuid("userId").Should().Be(userId);
        message.ReadString("title").Should().Be("Contract payload");
        message.ReadString("description").Should().Be("Fields the consumer relies on");
        ReadStatus(message, "status").Should().Be(TaskItemStatus.New);
        message.HasValue("previousStatus").Should().BeFalse(
            "a created task has no previous status, so the event must not report one");
    }

    [Fact]
    public async Task TheUpdatedEventReportsTheStatusTheTaskMovedTo()
    {
        await using var recorder = await _fixture.CreateEventRecorderAsync();
        using var client = _fixture.CreateHttpClient();

        var created = await CreateTaskAsync(client, "Status in the event", "Moved to in progress");

        using (var updateResponse = await client.PutAsJsonAsync(
                   $"/api/tasks/{created.Id}",
                   new UpdateTaskRequest(
                       "Status in the event",
                       "Moved to in progress",
                       TaskItemStatus.InProgress,
                       created.Version),
                   TaskApiJson.Options))
        {
            updateResponse.EnsureSuccessStatusCode();
        }

        var message = await recorder.WaitForAsync(
            message => message.ReadGuid("taskId") == created.Id
                && message.ReadString("changeType") == "task.updated",
            EventWaitTimeout);

        message.Should().NotBeNull("no update event for task {0} arrived on the queue. Messages seen: {1}",
            created.Id, Describe(recorder));

        message!.ReadString("status").Should().NotBeNullOrEmpty("the contract carries the status as a name");
        ReadStatus(message, "status").Should().Be(TaskItemStatus.InProgress);
        ReadStatus(message, "previousStatus").Should().Be(TaskItemStatus.New);
    }

    [Fact]
    public async Task EventsForDifferentTasksDoNotCrossAndEveryChangeArrivesOnce()
    {
        await using var recorder = await _fixture.CreateEventRecorderAsync();
        using var client = _fixture.CreateHttpClient();

        var firstTask = await CreateTaskAsync(client, "First task", "Changed once");
        var secondTask = await CreateTaskAsync(client, "Second task", "Never changed");

        var firstCreate = await recorder.WaitForAsync(
            message => message.ReadGuid("taskId") == firstTask.Id,
            EventWaitTimeout);

        firstCreate.Should().NotBeNull("no event for task {0} arrived on the queue. Messages seen: {1}",
            firstTask.Id, Describe(recorder));

        var secondCreate = await recorder.WaitForAsync(
            message => message.ReadGuid("taskId") == secondTask.Id,
            EventWaitTimeout);

        secondCreate.Should().NotBeNull("no event for task {0} arrived on the queue. Messages seen: {1}",
            secondTask.Id, Describe(recorder));

        // The recorder acknowledges every message it reads, so a task that was only created must not
        // show up a second time with an update or a delete event.
        recorder.Received.Count(message => message.ReadGuid("taskId") == secondTask.Id).Should().Be(1);
    }

    private static async Task<TaskDto> CreateTaskAsync(HttpClient client, string title, string description)
        => await CreateTaskAsync(client, Guid.NewGuid(), title, description);

    private static async Task<TaskDto> CreateTaskAsync(
        HttpClient client,
        Guid userId,
        string title,
        string description)
    {
        using var response = await client.PostAsJsonAsync(
            "/api/tasks",
            new CreateTaskRequest(userId, title, description),
            TaskApiJson.Options);

        response.EnsureSuccessStatusCode();

        var task = await response.Content.ReadFromJsonAsync<TaskDto>(TaskApiJson.Options);

        return task ?? throw new InvalidOperationException("The API did not return a task body.");
    }

    /// <summary>
    /// Reads a status name from the event and maps it to the domain enum, which is how a consumer
    /// that does not reference the Eventing assembly has to interpret the contract.
    /// </summary>
    /// <param name="message">Recorded event.</param>
    /// <param name="propertyName">Property that carries the status name.</param>
    /// <returns>The status the name stands for.</returns>
    private static TaskItemStatus ReadStatus(TaskEventMessage message, string propertyName)
    {
        var name = message.ReadString(propertyName);

        name.Should().NotBeNullOrEmpty($"the event must carry '{propertyName}' as a status name");

        return Enum.TryParse(name, ignoreCase: true, out TaskItemStatus status)
            ? status
            : throw new InvalidOperationException($"'{name}' is not a task status name.");
    }

    private static string Describe(TaskEventRecorder recorder) => recorder.Received.Count == 0
        ? "none"
        : string.Join(" | ", recorder.Received.Select(message => message.Body));
}
