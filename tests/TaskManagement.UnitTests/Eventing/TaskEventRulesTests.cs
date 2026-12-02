using FluentAssertions;
using TaskManagement.Eventing.Contracts;

namespace TaskManagement.UnitTests.Eventing;

/// <summary>
/// Tests for the rules that decide whether a received task event is worth recording. The listener records
/// an event whatever way it arrived, so an event with no task behind it must be refused over HTTP just as
/// it is on the queue, instead of being logged as a change with an empty identifier.
/// </summary>
public class TaskEventRulesTests
{
    private static readonly Guid TaskId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid OwnerId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static TaskChangedEventPayload BuildPayload(
        string changeType = TaskChangedEvent.CreatedType,
        Guid? taskId = null,
        Guid? userId = null,
        string title = "Rules title",
        string status = "New")
    {
        return new TaskChangedEventPayload
        {
            EventId = Guid.NewGuid(),
            ChangeType = changeType,
            TaskId = taskId ?? TaskId,
            UserId = userId ?? OwnerId,
            Title = title,
            Description = "Rules description",
            Status = status,
            CreatedAt = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc),
            UpdatedAt = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc),
            OccurredAt = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc)
        };
    }

    [Theory]
    [InlineData(TaskChangedEvent.CreatedType)]
    [InlineData(TaskChangedEvent.UpdatedType)]
    [InlineData(TaskChangedEvent.DeletedType)]
    [InlineData("TASK.UPDATED")]
    public void IsKnownChangeType_AcceptsTheChangeTypesThisServiceProduces(string changeType)
    {
        TaskEventRules.IsKnownChangeType(changeType).Should().BeTrue();
    }

    [Fact]
    public void IsKnownChangeType_RejectsAMissingChangeType()
    {
        TaskEventRules.IsKnownChangeType(null).Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("task.renamed")]
    [InlineData("task.created.v2")]
    public void IsKnownChangeType_RejectsAChangeTypeThisServiceDoesNotProduce(string changeType)
    {
        TaskEventRules.IsKnownChangeType(changeType).Should().BeFalse();
    }

    [Fact]
    public void IsRecordable_AcceptsAnEventThatCarriesTheIdentifiersOfAChange()
    {
        var accepted = TaskEventRules.IsRecordable(BuildPayload(), out var problem);

        accepted.Should().BeTrue();
        problem.Should().BeEmpty();
    }

    [Fact]
    public void IsRecordable_RefusesAnEventOfAnUnknownChangeType()
    {
        var accepted = TaskEventRules.IsRecordable(
            BuildPayload(changeType: "task.renamed"), out var problem);

        accepted.Should().BeFalse();
        problem.Should().Contain(nameof(TaskChangedEventPayload.ChangeType));
    }

    [Fact]
    public void IsRecordable_RefusesAnEventWithoutATask()
    {
        var accepted = TaskEventRules.IsRecordable(
            BuildPayload(taskId: Guid.Empty), out var problem);

        accepted.Should().BeFalse();
        problem.Should().Contain(nameof(TaskChangedEventPayload.TaskId));
    }

    [Fact]
    public void IsRecordable_RefusesAnEventWithoutAnOwner()
    {
        var accepted = TaskEventRules.IsRecordable(
            BuildPayload(userId: Guid.Empty), out var problem);

        accepted.Should().BeFalse();
        problem.Should().Contain(nameof(TaskChangedEventPayload.UserId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void IsRecordable_RefusesAnEventWithoutATitle(string title)
    {
        var accepted = TaskEventRules.IsRecordable(BuildPayload(title: title), out var problem);

        accepted.Should().BeFalse();
        problem.Should().Contain(nameof(TaskChangedEventPayload.Title));
    }

    [Theory]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("42")]
    public void IsRecordable_AcceptsAnEventWhoseStatusCannotBeNamedBecauseTheQueueRecordsItTheSameWay(string status)
    {
        // A status the producer did not name is a rendering problem, not a reason to drop the fact that
        // the task changed: the log records it as "unknown", exactly as it does for a queue message.
        var accepted = TaskEventRules.IsRecordable(BuildPayload(status: status), out var problem);

        accepted.Should().BeTrue();
        problem.Should().BeEmpty();
    }

    [Fact]
    public void IsRecordable_ThrowsOnAMissingEvent()
    {
        var act = () => TaskEventRules.IsRecordable(null!, out _);

        act.Should().Throw<ArgumentNullException>();
    }
}
