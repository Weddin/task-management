using System.Threading.Tasks;
using TaskManagement.Core.Entities;

namespace TaskManagement.Core.Abstractions;

/// <summary>
/// Publisher of task lifecycle events. The message broker stays behind this interface
/// so the application layer does not depend on a specific queue implementation.
/// </summary>
public interface ITaskEventPublisher
{
    /// <summary>
    /// Publishes an event about a created task.
    /// </summary>
    /// <param name="task">Created task.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task PublishCreatedAsync(TaskItem task, CancellationToken cancellationToken = default);

    /// <summary>
    /// Publishes an event about an updated task.
    /// </summary>
    /// <param name="task">Task after the changes.</param>
    /// <param name="previousStatus">Status of the task before the changes.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task PublishUpdatedAsync(TaskItem task, TaskItemStatus previousStatus, CancellationToken cancellationToken = default);

    /// <summary>
    /// Publishes an event about a deleted task.
    /// </summary>
    /// <param name="task">Snapshot of the deleted task.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task PublishDeletedAsync(TaskItem task, CancellationToken cancellationToken = default);
}
