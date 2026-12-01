namespace TaskManagement.Core.Entities;

/// <summary>
/// Lifecycle status of a task.
/// </summary>
public enum TaskItemStatus
{
    /// <summary>Task was created and has not been started.</summary>
    New = 0,

    /// <summary>Work on the task is in progress.</summary>
    InProgress = 1,

    /// <summary>Task is completed.</summary>
    Done = 2
}
