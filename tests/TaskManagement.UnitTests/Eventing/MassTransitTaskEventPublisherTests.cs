using FluentAssertions;
using MassTransit;
using Moq;
using TaskManagement.Core.Entities;
using TaskManagement.Eventing.Contracts;
using TaskManagement.Eventing.Publishers;

namespace TaskManagement.UnitTests.Eventing;

/// <summary>
/// Tests for what the producer actually puts on the broker: the change type, the status names, and
/// the rule that only an update has a previous status. A consumer decides what a task event means
/// from these fields, so inventing a transition for a created or deleted task is a contract error.
/// </summary>
public class MassTransitTaskEventPublisherTests
{
    private static readonly Guid OwnerId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly Mock<IPublishEndpoint> _publishEndpoint = new();
    private readonly TaskChangedEvent?[] _published = new TaskChangedEvent?[1];

    [Fact]
    public async Task PublishCreatedAsync_ReportsNoPreviousStatusBecauseTheTaskHasJustBeenCreated()
    {
        var task = new TaskItem(OwnerId, "Title", "Description");

        await Publisher().PublishCreatedAsync(task);

        _published[0]!.ChangeType.Should().Be(TaskChangedEvent.CreatedType);
        _published[0]!.Status.Should().Be("New");
        _published[0]!.PreviousStatus.Should().BeNull();
    }

    [Fact]
    public async Task PublishUpdatedAsync_ReportsTheStatusTheTaskMovedAwayFrom()
    {
        var task = new TaskItem(OwnerId, "Title", "Description");
        task.ChangeStatus(TaskItemStatus.InProgress);

        await Publisher().PublishUpdatedAsync(task, TaskItemStatus.New);

        _published[0]!.ChangeType.Should().Be(TaskChangedEvent.UpdatedType);
        _published[0]!.Status.Should().Be("InProgress");
        _published[0]!.PreviousStatus.Should().Be("New");
    }

    [Fact]
    public async Task PublishDeletedAsync_ReportsTheStatusOfTheDeletedTaskWithoutATransition()
    {
        var task = new TaskItem(OwnerId, "Title", "Description", TaskItemStatus.InProgress);

        await Publisher().PublishDeletedAsync(task);

        _published[0]!.ChangeType.Should().Be(TaskChangedEvent.DeletedType);
        _published[0]!.Status.Should().Be("InProgress");
        _published[0]!.PreviousStatus.Should().BeNull();
    }

    [Fact]
    public async Task PublishCreatedAsync_CarriesTheTaskContentAndTimestampsOfTheTask()
    {
        var task = new TaskItem(OwnerId, "Contract title", "Contract description");

        await Publisher().PublishCreatedAsync(task);

        _published[0]!.TaskId.Should().Be(task.Id);
        _published[0]!.UserId.Should().Be(OwnerId);
        _published[0]!.Title.Should().Be("Contract title");
        _published[0]!.Description.Should().Be("Contract description");
        _published[0]!.CreatedAt.Should().Be(task.CreatedAt);
        _published[0]!.UpdatedAt.Should().Be(task.UpdatedAt);
        _published[0]!.EventId.Should().NotBeEmpty();
        _published[0]!.OccurredAt.Should().NotBe(default);
    }

    private MassTransitTaskEventPublisher Publisher()
    {
        _publishEndpoint
            .Setup(endpoint => endpoint.Publish(It.IsAny<TaskChangedEvent>(), It.IsAny<CancellationToken>()))
            .Callback<TaskChangedEvent, CancellationToken>((domainEvent, _) => _published[0] = domainEvent)
            .Returns(Task.CompletedTask);

        return new MassTransitTaskEventPublisher(_publishEndpoint.Object);
    }
}
