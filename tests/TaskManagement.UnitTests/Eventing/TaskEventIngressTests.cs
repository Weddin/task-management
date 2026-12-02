using FluentAssertions;
using Microsoft.Extensions.Logging;
using TaskManagement.Eventing.Contracts;
using TaskManagement.Eventing.Ingress;

namespace TaskManagement.UnitTests.Eventing;

/// <summary>
/// Tests for the method the listener service exposes to the API. It is the synchronous half of the eventing:
/// what it accepts has to land in the log in the same shape as a queue event, and what it refuses has to be
/// refused with a reason instead of being recorded as a change with empty identifiers.
/// </summary>
public class TaskEventIngressTests
{
    private static readonly Guid TaskId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid OwnerId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    /// <summary>
    /// Logger that keeps the rendered messages so a test can read what the ingress actually recorded.
    /// </summary>
    private sealed class RecordingLogger : ILogger<TaskEventIngress>
    {
        public List<string> Messages { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
            => Messages.Add(formatter(state, exception));
    }

    private static TaskChangedEventPayload BuildPayload(
        string changeType = TaskChangedEvent.UpdatedType,
        Guid? taskId = null,
        Guid? userId = null,
        string title = "Ingress title",
        string status = "InProgress",
        string? previousStatus = "New")
    {
        return new TaskChangedEventPayload
        {
            EventId = Guid.NewGuid(),
            ChangeType = changeType,
            TaskId = taskId ?? TaskId,
            UserId = userId ?? OwnerId,
            Title = title,
            Description = "Ingress description",
            Status = status,
            PreviousStatus = previousStatus,
            CreatedAt = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc),
            UpdatedAt = new DateTime(2026, 1, 1, 10, 5, 0, DateTimeKind.Utc),
            OccurredAt = new DateTime(2026, 1, 1, 10, 5, 0, DateTimeKind.Utc)
        };
    }

    [Fact]
    public void TryAccept_AcceptsAnEventAndRecordsItInTheShapeTheQueueUses()
    {
        var logger = new RecordingLogger();
        var ingress = new TaskEventIngress(logger);
        var payload = BuildPayload();

        var accepted = ingress.TryAccept(payload, out var problem);

        accepted.Should().BeTrue();
        problem.Should().BeEmpty();

        // The point of the synchronous transport is that the log of the listener stays one readable record
        // of the change, whichever way the change reached it.
        logger.Messages.Should().ContainSingle()
            .Which.Should().StartWith($"Task event {TaskChangedEvent.UpdatedType}: ")
            .And.Contain($"TaskId={TaskId}")
            .And.Contain("Status=New->InProgress")
            .And.Contain($"EventId={payload.EventId}")
            .And.Contain("Source=http");
    }

    [Fact]
    public void TryAccept_RecordsAnUpdateThatKeptTheStatusWithoutATransition()
    {
        var logger = new RecordingLogger();
        var ingress = new TaskEventIngress(logger);

        var accepted = ingress.TryAccept(
            BuildPayload(status: "New", previousStatus: "New"), out _);

        accepted.Should().BeTrue();
        logger.Messages.Should().ContainSingle()
            .Which.Should().Contain("Status=New ");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("task.renamed")]
    public void TryAccept_RefusesAnEventOfAChangeItCannotAttributeToATask(string? changeType)
    {
        var logger = new RecordingLogger();
        var ingress = new TaskEventIngress(logger);

        var accepted = ingress.TryAccept(BuildPayload(changeType: changeType!), out var problem);

        accepted.Should().BeFalse();
        problem.Should().Contain(nameof(TaskChangedEventPayload.ChangeType));

        // A refused event is not recorded as a change, but the refusal itself is in the log: an event the
        // API pushed and the listener dropped must be visible somewhere.
        logger.Messages.Should().NotContain(message => message.StartsWith("Task event "));
        logger.Messages.Should().ContainSingle()
            .Which.Should().Contain("Refused a task event").And.Contain("received over http");
    }

    [Fact]
    public void TryAccept_RefusesAnEventWithoutATaskAndNamesTheMissingPart()
    {
        var logger = new RecordingLogger();
        var ingress = new TaskEventIngress(logger);

        var accepted = ingress.TryAccept(BuildPayload(taskId: Guid.Empty), out var problem);

        accepted.Should().BeFalse();
        problem.Should().Contain(nameof(TaskChangedEventPayload.TaskId));
        logger.Messages.Should().NotContain(message => message.StartsWith("Task event "));
    }

    [Fact]
    public void TryAccept_ThrowsOnAMissingEvent()
    {
        var ingress = new TaskEventIngress(new RecordingLogger());

        var act = () => ingress.TryAccept(null!, out _);

        act.Should().Throw<ArgumentNullException>();
    }
}
