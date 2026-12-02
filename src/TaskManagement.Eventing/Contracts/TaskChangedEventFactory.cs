using TaskManagement.Core.Entities;

namespace TaskManagement.Eventing.Contracts;

/// <summary>
/// Builds the integration event for a task change. Every transport uses this single factory, so the
/// JSON shape of a task event never depends on the transport that carries it, and two transports
/// describing the same change produce the same <see cref="TaskChangedEvent.EventId"/>.
/// </summary>
public static class TaskChangedEventFactory
{
    /// <summary>
    /// Creates the event for a created, updated or deleted task.
    /// </summary>
    /// <param name="task">Task as it is after the change, or the snapshot of a deleted task.</param>
    /// <param name="previousStatus">
    /// Status the task had before the change, or <see langword="null"/> when the event is not a status
    /// change: a created task has no earlier status, and a deleted task is described by
    /// <paramref name="task"/> itself.
    /// </param>
    /// <param name="changeType">
    /// One of <see cref="TaskChangedEvent.CreatedType"/>, <see cref="TaskChangedEvent.UpdatedType"/>,
    /// <see cref="TaskChangedEvent.DeletedType"/>.
    /// </param>
    /// <returns>The event ready for publication.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="task"/> is <see langword="null"/>.</exception>
    public static TaskChangedEvent Create(
        TaskItem task,
        TaskItemStatus? previousStatus,
        string changeType)
    {
        ArgumentNullException.ThrowIfNull(task);

        return new TaskChangedEvent
        {
            ChangeType = changeType,
            TaskId = task.Id,
            UserId = task.UserId,
            Title = task.Title,
            Description = task.Description,

            // The contract carries the status name, not the numeric value of the enum: MassTransit
            // serializes a .NET enum as a number by default, which a plain JSON consumer cannot read.
            Status = TaskStatusNames.Of(task.Status),

            // Only an update has a status to come from. Create has no earlier status, and delete
            // reports the status the task had, so neither event invents a transition.
            PreviousStatus = previousStatus is null
                ? null
                : TaskStatusNames.Of(previousStatus.Value),
            CreatedAt = task.CreatedAt,
            UpdatedAt = task.UpdatedAt
        };
    }
}
