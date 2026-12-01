using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TaskManagement.Core.Entities;
using TaskManagement.Core.Exceptions;
using TaskManagement.IntegrationTests.Fixture;

namespace TaskManagement.IntegrationTests.Persistence;

/// <summary>
/// Exercises the EF Core repository and application service behaviour against a real PostgreSQL
/// server: round trips, the row version lifecycle, and the optimistic concurrency conflict the unit
/// tests can only simulate with the in-memory provider.
/// </summary>
[Collection(IntegrationTestCollection.Name)]
public class TaskRepositoryTests
{
    private readonly IntegrationTestFixture _fixture;

    /// <summary>
    /// Initializes the tests with the shared fixture.
    /// </summary>
    /// <param name="fixture">Shared integration fixture.</param>
    public TaskRepositoryTests(IntegrationTestFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task AddAsync_ThenGetByIdAsync_ReadsTheStoredRowBackFromPostgres()
    {
        var userId = Guid.NewGuid();

        await using var scope = _fixture.CreateDatabaseScope();

        var task = new TaskItem(userId, "Persist in PostgreSQL", "Written through EfTaskRepository");
        await scope.Repository.AddAsync(task);

        var stored = await scope.Repository.GetByIdAsync(task.Id);

        stored.Should().NotBeNull();
        stored!.Id.Should().Be(task.Id);
        stored.UserId.Should().Be(userId);
        stored.Title.Should().Be("Persist in PostgreSQL");
        stored.Description.Should().Be("Written through EfTaskRepository");
        stored.Status.Should().Be(TaskItemStatus.New);
        stored.Version.Should().Be(1);
    }

    [Fact]
    public async Task GetAllByUserAsync_ReturnsOnlyTheOwnersTasksNewestFirst()
    {
        var ownerId = Guid.NewGuid();
        var otherOwnerId = Guid.NewGuid();

        await using var scope = _fixture.CreateDatabaseScope();

        var oldest = new TaskItem(ownerId, "Oldest", "First created");
        await scope.Repository.AddAsync(oldest);

        // A short pause keeps CreatedAt distinct, which is what the repository orders by.
        await Task.Delay(TimeSpan.FromMilliseconds(50));

        var newest = new TaskItem(ownerId, "Newest", "Created last");
        await scope.Repository.AddAsync(newest);

        await scope.Repository.AddAsync(new TaskItem(otherOwnerId, "Foreign", "Other owner"));

        var tasks = await scope.Repository.GetAllByUserAsync(ownerId);

        tasks.Should().HaveCount(2)
            .And.NotContain(task => task.UserId == otherOwnerId);
        tasks.Select(task => task.CreatedAt).Should().BeInDescendingOrder();
        tasks.First().Id.Should().Be(newest.Id);
    }

    [Fact]
    public async Task UpdateAsync_PersistsTheNewContentAndIncrementsTheVersion()
    {
        await using var scope = _fixture.CreateDatabaseScope();

        var task = new TaskItem(Guid.NewGuid(), "Before", "Original description");
        await scope.Repository.AddAsync(task);

        task.Update("After", "New description", TaskItemStatus.InProgress);
        await scope.Repository.UpdateAsync(task);

        await using var reader = _fixture.CreateDatabaseScope();
        var stored = await reader.Repository.GetByIdAsync(task.Id);

        stored!.Title.Should().Be("After");
        stored.Description.Should().Be("New description");
        stored.Status.Should().Be(TaskItemStatus.InProgress);
        stored.Version.Should().Be(2);
    }

    [Fact]
    public async Task UpdateAsync_IncreasesTheVersionByOneOnEveryAcceptedChange()
    {
        await using var scope = _fixture.CreateDatabaseScope();

        var task = new TaskItem(Guid.NewGuid(), "First title", "Description");
        await scope.Repository.AddAsync(task);

        task.Update("Second title", "Description", TaskItemStatus.InProgress);
        await scope.Repository.UpdateAsync(task);

        task.Update("Third title", "Description", TaskItemStatus.Done);
        await scope.Repository.UpdateAsync(task);

        await using var reader = _fixture.CreateDatabaseScope();
        var stored = await reader.Repository.GetByIdAsync(task.Id);

        stored!.Version.Should().Be(3);
    }

    [Fact]
    public async Task DeleteAsync_RemovesTheRowFromPostgres()
    {
        await using var scope = _fixture.CreateDatabaseScope();

        var task = new TaskItem(Guid.NewGuid(), "Temporary", "Will be deleted");
        await scope.Repository.AddAsync(task);

        var deleted = await scope.Repository.DeleteAsync(task.Id);

        deleted.Should().BeTrue();

        await using var reader = _fixture.CreateDatabaseScope();
        (await reader.Repository.GetByIdAsync(task.Id)).Should().BeNull();
    }

    [Fact]
    public async Task UpdateAsync_WithAStaleRowVersion_ThrowsTaskConcurrencyException()
    {
        await using var firstWriter = _fixture.CreateDatabaseScope();
        await using var secondWriter = _fixture.CreateDatabaseScope();

        var task = new TaskItem(Guid.NewGuid(), "Original", "Description");
        await firstWriter.Repository.AddAsync(task);

        // Both units of work read the same row while it is still at version 1.
        var firstCopy = await firstWriter.Repository.GetByIdAsync(task.Id);
        var secondCopy = await secondWriter.Repository.GetByIdAsync(task.Id);

        firstCopy!.Update("First writer wins", "Description", TaskItemStatus.InProgress);
        await firstWriter.Repository.UpdateAsync(firstCopy);

        // The second copy still carries the version 1 token it read before the first commit.
        secondCopy!.Update("Second writer is stale", "Description", TaskItemStatus.Done);

        var act = async () => await secondWriter.Repository.UpdateAsync(secondCopy);

        (await act.Should().ThrowAsync<TaskConcurrencyException>())
            .Where(exception => exception.TaskId == task.Id)
            .WithInnerException<DbUpdateConcurrencyException>();
    }

    [Fact]
    public async Task UpdateAsync_AfterAConcurrencyConflict_LeavesTheStoredRowUnchanged()
    {
        await using var firstWriter = _fixture.CreateDatabaseScope();
        await using var secondWriter = _fixture.CreateDatabaseScope();

        var task = new TaskItem(Guid.NewGuid(), "Original", "Description");
        await firstWriter.Repository.AddAsync(task);

        var firstCopy = await firstWriter.Repository.GetByIdAsync(task.Id);
        var secondCopy = await secondWriter.Repository.GetByIdAsync(task.Id);

        firstCopy!.Update("First writer wins", "Description", TaskItemStatus.InProgress);
        await firstWriter.Repository.UpdateAsync(firstCopy);

        secondCopy!.Update("Second writer is stale", "Description", TaskItemStatus.Done);

        await Assert.ThrowsAsync<TaskConcurrencyException>(
            async () => await secondWriter.Repository.UpdateAsync(secondCopy));

        await using var reader = _fixture.CreateDatabaseScope();
        var stored = await reader.Repository.GetByIdAsync(task.Id);

        stored!.Title.Should().Be("First writer wins");
        stored.Status.Should().Be(TaskItemStatus.InProgress);
        stored.Version.Should().Be(2);
    }
}
