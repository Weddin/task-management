using TaskManagement.Core.Entities;

namespace TaskManagement.Core.DTOs;

/// <summary>
/// Outward representation of a task, used by the API and by integration events.
/// </summary>
/// <param name="Id">Task identifier.</param>
/// <param name="UserId">Identifier of the user who owns the task.</param>
/// <param name="Title">Task title.</param>
/// <param name="Description">Task description.</param>
/// <param name="Status">Task status.</param>
/// <param name="CreatedAt">Creation timestamp in UTC.</param>
/// <param name="UpdatedAt">Last modification timestamp in UTC.</param>
/// <param name="Version">Row version of the task. Send it back in a PUT request to make the update
/// fail with 409 when somebody else changed the task in the meantime.</param>
public sealed record TaskDto(
    Guid Id,
    Guid UserId,
    string Title,
    string Description,
    TaskItemStatus Status,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    int Version)
{
    /// <summary>
    /// Maps a domain entity to its outward representation.
    /// </summary>
    /// <param name="task">Domain entity.</param>
    public static TaskDto FromEntity(TaskItem task) => new(
        task.Id,
        task.UserId,
        task.Title,
        task.Description,
        task.Status,
        task.CreatedAt,
        task.UpdatedAt,
        task.Version);
}
