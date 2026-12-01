using FluentAssertions;
using Moq;
using TaskManagement.Core.Abstractions;
using TaskManagement.Core.DTOs;
using TaskManagement.Core.Exceptions;
using TaskManagement.Core.Services;
using TaskManagement.Core.Entities;
using TaskManagement.Core.Repositories;

namespace TaskManagement.UnitTests.Core;

/// <summary>
/// Tests for the task use-case service: repository interaction, event publication and
/// error translation. The collaborators are mocked so no database or broker is involved.
/// </summary>
public class TaskServiceTests
{
    private static readonly Guid OwnerId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private readonly Mock<ITaskRepository> _repository = new();
    private readonly Mock<ITaskEventPublisher> _publisher = new();
    private readonly TaskService _service;

    public TaskServiceTests()
    {
        _service = new TaskService(
            _repository.Object,
            _publisher.Object,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<TaskService>.Instance);
    }

    [Fact]
    public async Task CreateAsync_StoresTheTaskAndPublishesTheCreatedEvent()
    {
        var request = new CreateTaskRequest(OwnerId, "Prepare the demo", "Slides and notes");

        var dto = await _service.CreateAsync(request);

        dto.Id.Should().NotBeEmpty();
        dto.UserId.Should().Be(OwnerId);
        dto.Title.Should().Be("Prepare the demo");
        dto.Status.Should().Be(TaskItemStatus.New);

        _repository.Verify(repo => repo.AddAsync(
            It.Is<TaskItem>(task => task.Id == dto.Id), CancellationToken.None), Times.Once);
        _publisher.Verify(publisher => publisher.PublishCreatedAsync(
            It.Is<TaskItem>(task => task.Id == dto.Id), CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_KeepsTheRequestedInitialStatus()
    {
        var request = new CreateTaskRequest(OwnerId, "Title", "Description", TaskItemStatus.InProgress);

        var dto = await _service.CreateAsync(request);

        dto.Status.Should().Be(TaskItemStatus.InProgress);
    }

    [Fact]
    public async Task CreateAsync_RejectsAnEmptyUserIdBeforeTouchingTheRepository()
    {
        var request = new CreateTaskRequest(Guid.Empty, "Title", "Description");

        var act = () => _service.CreateAsync(request);

        await act.Should().ThrowAsync<FluentValidation.ValidationException>();
        _repository.Verify(repo => repo.AddAsync(It.IsAny<TaskItem>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsTheStoredTask()
    {
        var task = new TaskItem(OwnerId, "Title", "Description");
        _repository.Setup(repo => repo.GetByIdAsync(task.Id, CancellationToken.None)).ReturnsAsync(task);

        var dto = await _service.GetByIdAsync(task.Id);

        dto.Id.Should().Be(task.Id);
        dto.Title.Should().Be("Title");
    }

    [Fact]
    public async Task GetByIdAsync_ThrowsTaskNotFoundWhenTheRepositoryHasNoRow()
    {
        var missingId = Guid.NewGuid();
        _repository.Setup(repo => repo.GetByIdAsync(missingId, CancellationToken.None))
            .ReturnsAsync((TaskItem?)null);

        var act = () => _service.GetByIdAsync(missingId);

        await act.Should().ThrowAsync<TaskNotFoundException>()
            .Where(error => error.TaskId == missingId);
    }

    [Fact]
    public async Task GetAllByUserAsync_MapsEveryStoredTask()
    {
        var first = new TaskItem(OwnerId, "First", "A");
        var second = new TaskItem(OwnerId, "Second", "B");
        _repository.Setup(repo => repo.GetAllByUserAsync(OwnerId, CancellationToken.None))
            .ReturnsAsync(new List<TaskItem> { first, second });

        var dtos = await _service.GetAllByUserAsync(OwnerId);

        dtos.Should().HaveCount(2)
            .And.ContainSingle(dto => dto.Title == "First")
            .And.ContainSingle(dto => dto.Title == "Second");
    }

    [Fact]
    public async Task UpdateAsync_PersistsChangesAndReportsThePreviousStatusToThePublisher()
    {
        var task = new TaskItem(OwnerId, "Old title", "Old description");
        _repository.Setup(repo => repo.GetByIdAsync(task.Id, CancellationToken.None)).ReturnsAsync(task);

        var dto = await _service.UpdateAsync(task.Id, new UpdateTaskRequest("New title", "New description", TaskItemStatus.InProgress));

        dto.Title.Should().Be("New title");
        dto.Status.Should().Be(TaskItemStatus.InProgress);

        _repository.Verify(repo => repo.UpdateAsync(
            It.Is<TaskItem>(item => item.Id == task.Id && item.Version == 2), CancellationToken.None), Times.Once);
        _publisher.Verify(publisher => publisher.PublishUpdatedAsync(
            It.IsAny<TaskItem>(), TaskItemStatus.New, CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_TranslatesADomainViolationIntoTaskValidationException()
    {
        var task = new TaskItem(OwnerId, "Title", "Description");
        _repository.Setup(repo => repo.GetByIdAsync(task.Id, CancellationToken.None)).ReturnsAsync(task);

        // Done cannot be reopened, so this update violates the domain rules.
        task.ChangeStatus(TaskItemStatus.Done);

        var act = () => _service.UpdateAsync(task.Id, new UpdateTaskRequest("Title", "Description", TaskItemStatus.New));

        await act.Should().ThrowAsync<TaskValidationException>();
        _repository.Verify(repo => repo.UpdateAsync(It.IsAny<TaskItem>(), It.IsAny<CancellationToken>()), Times.Never);
        _publisher.Verify(publisher => publisher.PublishUpdatedAsync(It.IsAny<TaskItem>(), It.IsAny<TaskItemStatus>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_ThrowsTaskNotFoundForAnUnknownIdentifier()
    {
        var missingId = Guid.NewGuid();
        _repository.Setup(repo => repo.GetByIdAsync(missingId, CancellationToken.None))
            .ReturnsAsync((TaskItem?)null);

        var act = () => _service.UpdateAsync(missingId, new UpdateTaskRequest("Title", "Description", TaskItemStatus.InProgress));

        await act.Should().ThrowAsync<TaskNotFoundException>();
    }

    [Fact]
    public async Task UpdateAsync_RejectsARequestBasedOnAnOutdatedVersion()
    {
        var task = new TaskItem(OwnerId, "Title", "Description");
        task.Rename("Renamed by another request");

        _repository.Setup(repo => repo.GetByIdAsync(task.Id, CancellationToken.None)).ReturnsAsync(task);

        var act = () => _service.UpdateAsync(
            task.Id,
            new UpdateTaskRequest("My edit", "Description", TaskItemStatus.InProgress, Version: 1));

        await act.Should().ThrowAsync<TaskConcurrencyException>()
            .Where(exception => exception.TaskId == task.Id);
        _repository.Verify(repo => repo.UpdateAsync(It.IsAny<TaskItem>(), It.IsAny<CancellationToken>()), Times.Never);
        _publisher.Verify(publisher => publisher.PublishUpdatedAsync(It.IsAny<TaskItem>(), It.IsAny<TaskItemStatus>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_AcceptsARequestThatCarriesTheCurrentVersion()
    {
        var task = new TaskItem(OwnerId, "Old title", "Old description");
        _repository.Setup(repo => repo.GetByIdAsync(task.Id, CancellationToken.None)).ReturnsAsync(task);

        var dto = await _service.UpdateAsync(
            task.Id,
            new UpdateTaskRequest("New title", "New description", TaskItemStatus.InProgress, Version: 1));

        dto.Version.Should().Be(2);
    }

    [Fact]
    public async Task UpdateAsync_KeepsTheCurrentStatusWhenTheRequestRepeatsIt()
    {
        var task = new TaskItem(OwnerId, "Old title", "Old description");
        task.ChangeStatus(TaskItemStatus.InProgress);

        _repository.Setup(repo => repo.GetByIdAsync(task.Id, CancellationToken.None)).ReturnsAsync(task);

        var dto = await _service.UpdateAsync(
            task.Id,
            new UpdateTaskRequest("New title", "New description", TaskItemStatus.InProgress, Version: 2));

        dto.Status.Should().Be(TaskItemStatus.InProgress);
        dto.Title.Should().Be("New title");
        dto.Version.Should().Be(3);
    }

    [Fact]
    public async Task DeleteAsync_RemovesTheTaskAndPublishesTheDeletedEvent()
    {
        var task = new TaskItem(OwnerId, "Title", "Description");
        _repository.Setup(repo => repo.GetByIdAsync(task.Id, CancellationToken.None)).ReturnsAsync(task);
        _repository.Setup(repo => repo.DeleteAsync(task.Id, CancellationToken.None)).ReturnsAsync(true);

        await _service.DeleteAsync(task.Id);

        _repository.Verify(repo => repo.DeleteAsync(task.Id, CancellationToken.None), Times.Once);
        _publisher.Verify(publisher => publisher.PublishDeletedAsync(
            It.Is<TaskItem>(item => item.Id == task.Id), CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_ThrowsTaskNotFoundForAnUnknownIdentifier()
    {
        var missingId = Guid.NewGuid();
        _repository.Setup(repo => repo.GetByIdAsync(missingId, CancellationToken.None))
            .ReturnsAsync((TaskItem?)null);

        var act = () => _service.DeleteAsync(missingId);

        await act.Should().ThrowAsync<TaskNotFoundException>();
        _repository.Verify(repo => repo.DeleteAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_ReportsAPublicationFailureAfterTheWriteCommitted()
    {
        _publisher.Setup(publisher => publisher.PublishCreatedAsync(It.IsAny<TaskItem>(), CancellationToken.None))
            .ThrowsAsync(new InvalidOperationException("broker unavailable"));

        var act = () => _service.CreateAsync(new CreateTaskRequest(OwnerId, "Title", "Description"));

        await act.Should().ThrowAsync<TaskEventPublicationException>()
            .Where(error => error.InnerCause == "broker unavailable");
        _repository.Verify(repo => repo.AddAsync(It.IsAny<TaskItem>(), CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_PropagatesCancellationWithoutWrappingIt()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        _repository.Setup(repo => repo.AddAsync(It.IsAny<TaskItem>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException(cts.Token));

        var act = () => _service.CreateAsync(new CreateTaskRequest(OwnerId, "Title", "Description"), cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
