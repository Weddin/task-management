using TaskManagement.Core.Entities;

namespace TaskManagement.Core.DTOs;

/// <summary>
/// Input data for updating a task.
/// </summary>
/// <param name="Title">New task title.</param>
/// <param name="Description">New task description.</param>
/// <param name="Status">New task status. Re-applying the current status is allowed and updates
/// the content without changing the status.</param>
/// <param name="Version">Optional row version the update is based on, as returned by a previous
/// read. When it is present and no longer matches the stored version, the update is rejected
/// with 409 instead of silently overwriting a newer change.</param>
public sealed record UpdateTaskRequest(
    string Title,
    string Description,
    TaskItemStatus Status,
    int? Version = null);
