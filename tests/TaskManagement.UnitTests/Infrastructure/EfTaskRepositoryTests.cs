using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TaskManagement.Core.Entities;
using TaskManagement.Core.Exceptions;
using TaskManagement.Infrastructure.Persistence;
using TaskManagement.Infrastructure.Repositories;

namespace TaskManagement.UnitTests.Infrastructure;

/// <summary>
/// Tests for the EF Core repository: query behaviour and optimistic concurrency translation.
/// The in-memory provider stands in for PostgreSQL, so the repository logic is exercised without
/// a live database. Behaviour that depends on the PostgreSQL provider is covered by the
/// integration tests instead.
/// </summary>
public class EfTaskRepositoryTests : IDisposable
{
    private static readonly Guid OwnerId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private readonly TaskDbContext _dbContext;
    private readonly EfTaskRepository _repository;

    public EfTaskRepositoryTests()
    {
        var options = new DbContextOptionsBuilder<TaskDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        _dbContext = new TaskDbContext(options);
        _repository = new EfTaskRepository(new TaskDbContextProvider(_dbContext));
    }

    [Fact]
    public async Task AddAsync_ThenGetByIdAsync_ReturnsTheSameContent()
    {
        var task = new TaskItem(OwnerId, "Ship the API", "Endpoints and tests");

        await _repository.AddAsync(task);

        var stored = await _repository.GetByIdAsync(task.Id);

        stored.Should().NotBeNull();
        stored!.Title.Should().Be("Ship the API");
        stored.Description.Should().Be("Endpoints and tests");
        stored.Status.Should().Be(TaskItemStatus.New);
        stored.Version.Should().Be(1);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsNullForAnUnknownIdentifier()
    {
        var stored = await _repository.GetByIdAsync(Guid.NewGuid());

        stored.Should().BeNull();
    }

    [Fact]
    public async Task GetAllByUserAsync_ReturnsOnlyOwnersTasksNewestFirst()
    {
        var otherUser = Guid.NewGuid();
        var first = new TaskItem(OwnerId, "First", "A");
        var second = new TaskItem(OwnerId, "Second", "B");
        var foreign = new TaskItem(otherUser, "Foreign", "C");

        await _repository.AddAsync(first);
        await _repository.AddAsync(foreign);
        // Renaming advances UpdatedAt, which makes this task the newest one in the store.
        second.Rename("Second");
        await _repository.AddAsync(second);

        var tasks = await _repository.GetAllByUserAsync(OwnerId);

        tasks.Should().HaveCount(2)
            .And.NotContain(task => task.UserId == otherUser);
        tasks.Select(task => task.CreatedAt).Should().BeInDescendingOrder();
    }

    [Fact]
    public async Task UpdateAsync_PersistsTheNewContentAndVersion()
    {
        var task = new TaskItem(OwnerId, "Before", "Description");
        await _repository.AddAsync(task);

        task.Update("After", "Updated description", TaskItemStatus.InProgress);
        await _repository.UpdateAsync(task);

        var stored = await _repository.GetByIdAsync(task.Id);

        stored!.Title.Should().Be("After");
        stored.Status.Should().Be(TaskItemStatus.InProgress);
        stored.Version.Should().Be(2);
    }

    [Fact]
    public async Task UpdateAsync_TranslatesAStaleRowVersionIntoAConcurrencyConflict()
    {
        var task = new TaskItem(OwnerId, "Title", "Description");
        await _repository.AddAsync(task);

        // A competing request commits first: the stored row moves to version 2 while this
        // instance still carries the version 1 token it read earlier.
        var committedByOtherRequest = await _dbContext.Tasks.SingleAsync(item => item.Id == task.Id);
        committedByOtherRequest.Update("Competing edit", "Description", TaskItemStatus.InProgress);
        await _repository.UpdateAsync(committedByOtherRequest);

        // The stale copy is detached from the unit of work so EF Core compares its original
        // token against the stored row instead of merging it with the freshly tracked instance.
        var staleCopy = await _dbContext.Tasks.SingleAsync(item => item.Id == task.Id);
        _dbContext.Entry(staleCopy).State = EntityState.Detached;

        // This client read the task while it was still new, so its edit moves New -> InProgress.
        staleCopy.Update("My edit", "Description", TaskItemStatus.Done);

        var act = async () => await _repository.UpdateAsync(staleCopy);

        (await act.Should().ThrowAsync<TaskConcurrencyException>())
            .Where(exception => exception.TaskId == task.Id)
            .WithInnerException<DbUpdateConcurrencyException>();
    }

    [Fact]
    public async Task DeleteAsync_RemovesTheRowAndReportsSuccess()
    {
        var task = new TaskItem(OwnerId, "Title", "Description");
        await _repository.AddAsync(task);

        var deleted = await _repository.DeleteAsync(task.Id);

        deleted.Should().BeTrue();
        (await _repository.GetByIdAsync(task.Id)).Should().BeNull();
    }

    [Fact]
    public async Task DeleteAsync_ReportsFalseForAnUnknownIdentifier()
    {
        var deleted = await _repository.DeleteAsync(Guid.NewGuid());

        deleted.Should().BeFalse();
    }

    public void Dispose() => _dbContext.Dispose();
}
