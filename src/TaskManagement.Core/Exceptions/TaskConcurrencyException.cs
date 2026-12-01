namespace TaskManagement.Core.Exceptions;

/// <summary>
/// Concurrent modification of a task: the stored row version no longer matches the version
/// that was read (optimistic concurrency conflict). Thrown by the application service when a
/// client sends an outdated version and by the repository when the stored row changed underneath.
/// </summary>
public sealed class TaskConcurrencyException : ApplicationErrorException
{
    /// <summary>
    /// Initializes the error for the conflicting task.
    /// </summary>
    /// <param name="taskId">Identifier of the conflicting task.</param>
    /// <param name="innerCause">Lower level error reported by the storage, when there is one.</param>
    public TaskConcurrencyException(Guid taskId, Exception? innerCause = null)
        : base($"Task {taskId} was modified by another process. Retry the operation.", innerCause)
    {
        TaskId = taskId;
    }

    /// <summary>Identifier of the task the conflict relates to.</summary>
    public Guid TaskId { get; }
}
