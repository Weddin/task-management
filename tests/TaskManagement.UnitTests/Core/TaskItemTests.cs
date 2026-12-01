using FluentAssertions;
using TaskManagement.Core.Entities;

namespace TaskManagement.UnitTests.Core;

/// <summary>
/// Tests for the task aggregate: invariants, allowed status transitions and version handling.
/// </summary>
public class TaskItemTests
{
    private static readonly Guid OwnerId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public void Constructor_InitializesTimestampsAndFirstVersion()
    {
        var before = DateTime.UtcNow;
        var task = new TaskItem(OwnerId, "Write README", "Document the run steps.");

        var after = DateTime.UtcNow;

        task.Id.Should().NotBeEmpty();
        task.UserId.Should().Be(OwnerId);
        task.Title.Should().Be("Write README");
        task.Description.Should().Be("Document the run steps.");
        task.Status.Should().Be(TaskItemStatus.New);
        task.Version.Should().Be(1);
        task.CreatedAt.Should().BeOnOrAfter(before).And.BeOnOrBefore(after);
        task.UpdatedAt.Should().Be(task.CreatedAt);
    }

    [Fact]
    public void Constructor_RejectsEmptyUserId()
    {
        var act = () => new TaskItem(Guid.Empty, "Title", "Description");

        act.Should().Throw<FluentValidation.ValidationException>()
            .WithMessage("*User identifier is required*");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_RejectsMissingTitle(string? title)
    {
        var act = () => new TaskItem(OwnerId, title!, "Description");

        act.Should().Throw<FluentValidation.ValidationException>();
    }

    [Fact]
    public void Constructor_RejectsTitleLongerThanTheDomainLimit()
    {
        var title = new string('t', TaskItem.MaxTitleLength + 1);

        var act = () => new TaskItem(OwnerId, title, "Description");

        act.Should().Throw<FluentValidation.ValidationException>()
            .WithMessage($"*{TaskItem.MaxTitleLength}*");
    }

    [Fact]
    public void Constructor_RejectsDescriptionLongerThanTheDomainLimit()
    {
        var description = new string('d', TaskItem.MaxDescriptionLength + 1);

        var act = () => new TaskItem(OwnerId, "Title", description);

        act.Should().Throw<FluentValidation.ValidationException>();
    }

    [Fact]
    public void Constructor_AcceptsTextExactlyAtTheLengthLimits()
    {
        var task = new TaskItem(
            OwnerId,
            new string('t', TaskItem.MaxTitleLength),
            new string('d', TaskItem.MaxDescriptionLength));

        task.Title.Length.Should().Be(TaskItem.MaxTitleLength);
        task.Description.Length.Should().Be(TaskItem.MaxDescriptionLength);
    }

    [Theory]
    [InlineData(TaskItemStatus.New, TaskItemStatus.InProgress)]
    [InlineData(TaskItemStatus.New, TaskItemStatus.Done)]
    [InlineData(TaskItemStatus.InProgress, TaskItemStatus.New)]
    [InlineData(TaskItemStatus.InProgress, TaskItemStatus.Done)]
    public void ChangeStatus_AllowsLifecycleTransitions(TaskItemStatus from, TaskItemStatus to)
    {
        var task = new TaskItem(OwnerId, "Title", "Description");

        if (from == TaskItemStatus.InProgress)
        {
            task.ChangeStatus(TaskItemStatus.InProgress);
        }

        task.ChangeStatus(to);

        task.Status.Should().Be(to);
    }

    [Theory]
    [InlineData(TaskItemStatus.New)]
    [InlineData(TaskItemStatus.InProgress)]
    public void ChangeStatus_RejectsReopeningACompletedTask(TaskItemStatus to)
    {
        var task = new TaskItem(OwnerId, "Title", "Description");
        task.ChangeStatus(to);
        task.ChangeStatus(TaskItemStatus.Done);

        var act = () => task.ChangeStatus(to);

        act.Should().Throw<FluentValidation.ValidationException>()
            .WithMessage($"*Done -> {to}*");
        task.Status.Should().Be(TaskItemStatus.Done);
    }

    [Theory]
    [InlineData(TaskItemStatus.New)]
    [InlineData(TaskItemStatus.InProgress)]
    [InlineData(TaskItemStatus.Done)]
    public void ChangeStatus_AcceptsReApplyingTheCurrentStatusAsANoOp(TaskItemStatus status)
    {
        var task = new TaskItem(OwnerId, "Title", "Description");

        if (status != TaskItemStatus.New)
        {
            task.ChangeStatus(status);
        }

        var versionBefore = task.Version;

        task.ChangeStatus(status);

        task.Status.Should().Be(status);
        task.Version.Should().Be(versionBefore + 1);
    }

    [Fact]
    public void CanTransitionTo_ReportsTheSameRulesChangeStatusEnforces()
    {
        var task = new TaskItem(OwnerId, "Title", "Description");

        task.CanTransitionTo(TaskItemStatus.New).Should().BeTrue();
        task.CanTransitionTo(TaskItemStatus.InProgress).Should().BeTrue();
        task.CanTransitionTo(TaskItemStatus.Done).Should().BeTrue();

        task.ChangeStatus(TaskItemStatus.Done);

        task.CanTransitionTo(TaskItemStatus.New).Should().BeFalse();
        task.CanTransitionTo(TaskItemStatus.InProgress).Should().BeFalse();
        task.CanTransitionTo(TaskItemStatus.Done).Should().BeTrue();
    }

    [Fact]
    public void Update_ChangesContentAndBumpsTheVersion()
    {
        var task = new TaskItem(OwnerId, "Old title", "Old description");
        var createdAt = task.CreatedAt;

        task.Update("New title", "New description", TaskItemStatus.InProgress);

        task.Title.Should().Be("New title");
        task.Description.Should().Be("New description");
        task.Status.Should().Be(TaskItemStatus.InProgress);
        task.Version.Should().Be(2);
        task.CreatedAt.Should().Be(createdAt);
    }

    [Fact]
    public void Update_RejectsAnInvalidTransitionWithoutChangingContent()
    {
        var task = new TaskItem(OwnerId, "Old title", "Old description");
        task.ChangeStatus(TaskItemStatus.Done);

        var act = () => task.Update("New title", "New description", TaskItemStatus.InProgress);

        act.Should().Throw<FluentValidation.ValidationException>();
        task.Title.Should().Be("Old title");
        task.Description.Should().Be("Old description");
        task.Status.Should().Be(TaskItemStatus.Done);
        task.Version.Should().Be(2);
    }

    [Fact]
    public void Update_AcceptsARequestThatKeepsTheCurrentStatus()
    {
        var task = new TaskItem(OwnerId, "Old title", "Old description");
        task.ChangeStatus(TaskItemStatus.Done);

        task.Update("Closed", "Nothing left to do", TaskItemStatus.Done);

        task.Title.Should().Be("Closed");
        task.Description.Should().Be("Nothing left to do");
        task.Status.Should().Be(TaskItemStatus.Done);
        task.Version.Should().Be(3);
    }

    [Fact]
    public void Update_RejectsInvalidContentEvenWhenTheTransitionIsValid()
    {
        var task = new TaskItem(OwnerId, "Title", "Description");

        var act = () => task.Update(string.Empty, "Description", TaskItemStatus.InProgress);

        act.Should().Throw<FluentValidation.ValidationException>();
        task.Status.Should().Be(TaskItemStatus.New);
    }

    [Fact]
    public void RenameAndChangeDescription_TouchTheRowVersion()
    {
        var task = new TaskItem(OwnerId, "Title", "Description");

        task.Rename("Renamed");
        task.ChangeDescription("Changed description");

        task.Title.Should().Be("Renamed");
        task.Description.Should().Be("Changed description");
        task.Version.Should().Be(3);
    }
}
