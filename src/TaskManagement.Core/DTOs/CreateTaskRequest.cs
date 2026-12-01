using System.Text.Json.Serialization;
using TaskManagement.Core.Entities;

namespace TaskManagement.Core.DTOs;

/// <summary>
/// Contract for creating a task.
/// </summary>
/// <param name="UserId">Identifier of the owner of the new task.</param>
/// <param name="Title">Short summary of the work to be done.</param>
/// <param name="Description">Free-form details of the task. Required, may be empty.</param>
/// <param name="Status">Initial status. Defaults to <see cref="TaskItemStatus.New" />. A new task
/// starts its lifecycle, so it cannot be created as <see cref="TaskItemStatus.Done" />.</param>
public record CreateTaskRequest(
    [property: JsonRequired] Guid UserId,
    [property: JsonRequired] string Title,
    [property: JsonRequired] string Description,
    TaskItemStatus Status = TaskItemStatus.New);
