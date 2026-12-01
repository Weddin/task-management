namespace TaskManagement.Core.Exceptions;

/// <summary>
/// The requested task does not exist in the store.
/// </summary>
public sealed class TaskNotFoundException : ApplicationErrorException
{
    /// <summary>
    /// Initializes the error for the requested task identifier.
    /// </summary>
    /// <param name="taskId">Identifier of the requested task.</param>
    public TaskNotFoundException(Guid taskId)
        : base($"Task with identifier {taskId} was not found.")
    {
        TaskId = taskId;
    }

    /// <summary>Identifier of the requested task.</summary>
    public Guid TaskId { get; }
}
