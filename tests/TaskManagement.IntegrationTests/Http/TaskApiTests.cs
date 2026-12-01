using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using TaskManagement.Core.DTOs;
using TaskManagement.Core.Entities;
using TaskManagement.IntegrationTests.Fixture;

namespace TaskManagement.IntegrationTests.Http;

/// <summary>
/// Full HTTP contract of the task API, exercised through <c>WebApplicationFactory</c> against the
/// real API host, the real PostgreSQL database and the real broker.
/// </summary>
[Collection(IntegrationTestCollection.Name)]
public class TaskApiTests
{
    private readonly IntegrationTestFixture _fixture;

    /// <summary>
    /// Initializes the tests with the shared fixture.
    /// </summary>
    /// <param name="fixture">Shared integration fixture.</param>
    public TaskApiTests(IntegrationTestFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Health_Returns200()
    {
        using var client = _fixture.CreateHttpClient();
        using var response = await client.GetAsync("/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CreateTask_Returns201WithVersionOneAndAPointerToTheTask()
    {
        using var client = _fixture.CreateHttpClient();
        var userId = Guid.NewGuid();

        using var response = await client.PostAsJsonAsync(
            "/api/tasks",
            new CreateTaskRequest(userId, "Write integration tests", "Against a real database"),
            TaskApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location.Should().NotBeNull();

        var task = await ReadTaskAsync(response);

        task.Id.Should().NotBeEmpty();
        task.UserId.Should().Be(userId);
        task.Status.Should().Be(TaskItemStatus.New);
        task.Version.Should().Be(1);

        response.Headers.Location!.ToString().Should().Be($"/api/tasks/{task.Id}");
    }

    [Fact]
    public async Task CreateTaskWithDoneStatus_Returns400()
    {
        using var client = _fixture.CreateHttpClient();

        using var response = await client.PostAsJsonAsync(
            "/api/tasks",
            new CreateTaskRequest(Guid.NewGuid(), "Already finished", "A new task cannot be done", TaskItemStatus.Done),
            TaskApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreateTaskWithAnEmptyTitle_ReturnsAValidationProblemJsonBody()
    {
        using var client = _fixture.CreateHttpClient();

        using var response = await client.PostAsJsonAsync(
            "/api/tasks",
            new CreateTaskRequest(Guid.NewGuid(), string.Empty, "The title is missing"),
            TaskApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");

        var body = await response.Content.ReadAsStringAsync();
        body.Should().ContainEquivalentOf("title");
    }

    [Fact]
    public async Task GetTask_ReturnsTheTaskThatWasCreatedThroughHttp()
    {
        using var client = _fixture.CreateHttpClient();
        var userId = Guid.NewGuid();

        var created = await CreateTaskAsync(client, userId, "Read me back", "Created over HTTP");

        using var response = await client.GetAsync($"/api/tasks/{created.Id}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var stored = await ReadTaskAsync(response);

        stored.Id.Should().Be(created.Id);
        stored.Title.Should().Be("Read me back");
        stored.Status.Should().Be(TaskItemStatus.New);
        stored.Version.Should().Be(1);
    }

    [Fact]
    public async Task GetTask_WithAnUnknownIdentifier_Returns404()
    {
        using var client = _fixture.CreateHttpClient();

        using var response = await client.GetAsync($"/api/tasks/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task GetTasks_ReturnsOnlyTheTasksOfTheRequestedUser()
    {
        using var client = _fixture.CreateHttpClient();
        var ownerId = Guid.NewGuid();
        var otherOwnerId = Guid.NewGuid();

        await CreateTaskAsync(client, ownerId, "Owned one", "Belongs to the queried user");
        await CreateTaskAsync(client, ownerId, "Owned two", "Belongs to the queried user");
        await CreateTaskAsync(client, otherOwnerId, "Foreign", "Belongs to another user");

        using var response = await client.GetAsync($"/api/tasks?userId={ownerId}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var tasks = await response.Content.ReadFromJsonAsync<IReadOnlyList<TaskDto>>(TaskApiJson.Options);

        tasks.Should().NotBeNull();
        tasks!.Should().HaveCount(2)
            .And.OnlyContain(task => task.UserId == ownerId);
    }

    [Fact]
    public async Task GetTasks_WithAnEmptyUserId_Returns400()
    {
        using var client = _fixture.CreateHttpClient();

        using var response = await client.GetAsync("/api/tasks?userId=00000000-0000-0000-0000-000000000000");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetTasks_WithoutTheUserIdParameter_Returns400()
    {
        using var client = _fixture.CreateHttpClient();

        using var response = await client.GetAsync("/api/tasks");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task UpdateTask_RepeatingTheCurrentStatus_Returns200WithAnIncrementedVersion()
    {
        using var client = _fixture.CreateHttpClient();

        var created = await CreateTaskAsync(client, Guid.NewGuid(), "Idempotent update", "Status stays the same");

        using var response = await client.PutAsJsonAsync(
            $"/api/tasks/{created.Id}",
            new UpdateTaskRequest("Idempotent update", "Status stays the same", TaskItemStatus.New, created.Version),
            TaskApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var updated = await ReadTaskAsync(response);

        updated.Status.Should().Be(TaskItemStatus.New);
        updated.Version.Should().Be(2);
    }

    [Fact]
    public async Task UpdateTask_WithTheVersionFromTheLastRead_Returns200AndIncrementsTheVersion()
    {
        using var client = _fixture.CreateHttpClient();

        var created = await CreateTaskAsync(client, Guid.NewGuid(), "Optimistic update", "Version is sent back");

        using var response = await client.PutAsJsonAsync(
            $"/api/tasks/{created.Id}",
            new UpdateTaskRequest(
                "Optimistic update",
                "Version is sent back",
                TaskItemStatus.InProgress,
                created.Version),
            TaskApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var updated = await ReadTaskAsync(response);

        updated.Status.Should().Be(TaskItemStatus.InProgress);
        updated.Version.Should().Be(2);
    }

    [Fact]
    public async Task UpdateTask_WithoutAVersion_Returns200BecauseTheVersionIsOptional()
    {
        using var client = _fixture.CreateHttpClient();

        var created = await CreateTaskAsync(client, Guid.NewGuid(), "No version sent", "Omitting the version is allowed");

        using var response = await client.PutAsJsonAsync(
            $"/api/tasks/{created.Id}",
            new UpdateTaskRequest("No version sent", "Omitting the version is allowed", TaskItemStatus.InProgress),
            TaskApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var updated = await ReadTaskAsync(response);

        updated.Version.Should().Be(2);
    }

    [Fact]
    public async Task UpdateTask_WithAStaleVersion_Returns409()
    {
        using var client = _fixture.CreateHttpClient();

        var created = await CreateTaskAsync(client, Guid.NewGuid(), "Stale writer", "Sends an old version");

        // Somebody else moves the task forward first, so the version this client holds is outdated.
        using (var competingUpdate = await client.PutAsJsonAsync(
                   $"/api/tasks/{created.Id}",
                   new UpdateTaskRequest("Competing writer", "Changed first", TaskItemStatus.InProgress),
                   TaskApiJson.Options))
        {
            competingUpdate.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        using var response = await client.PutAsJsonAsync(
            $"/api/tasks/{created.Id}",
            new UpdateTaskRequest("Stale writer", "Sends an old version", TaskItemStatus.Done, created.Version),
            TaskApiJson.Options);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task DeleteTask_Returns204AndTheTaskIsGoneAfterwards()
    {
        using var client = _fixture.CreateHttpClient();

        var created = await CreateTaskAsync(client, Guid.NewGuid(), "Delete me", "Removed over HTTP");

        using (var deleteResponse = await client.DeleteAsync($"/api/tasks/{created.Id}"))
        {
            deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        using var getResponse = await client.GetAsync($"/api/tasks/{created.Id}");

        getResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static async Task<TaskDto> CreateTaskAsync(
        HttpClient client,
        Guid userId,
        string title,
        string description,
        TaskItemStatus status = TaskItemStatus.New)
    {
        using var response = await client.PostAsJsonAsync(
            "/api/tasks",
            new CreateTaskRequest(userId, title, description, status),
            TaskApiJson.Options);

        response.EnsureSuccessStatusCode();

        return await ReadTaskAsync(response);
    }

    private static async Task<TaskDto> ReadTaskAsync(HttpResponseMessage response)
    {
        var task = await response.Content.ReadFromJsonAsync<TaskDto>(TaskApiJson.Options);

        return task ?? throw new InvalidOperationException("The API did not return a task body.");
    }
}
