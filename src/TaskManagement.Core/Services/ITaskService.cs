using TaskManagement.Core.DTOs;

namespace TaskManagement.Core.Services;

/// <summary>
/// Contract of the task management use cases consumed by the API layer.
/// </summary>
public interface ITaskService
{
    /// <summary>
    /// Creates a task for a user.
    /// </summary>
    /// <param name="request">Creation data.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Created task.</returns>
    Task<TaskDto> CreateAsync(CreateTaskRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads a single task.
    /// </summary>
    /// <param name="taskId">Task identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The task.</returns>
    Task<TaskDto> GetByIdAsync(Guid taskId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads all tasks of a user, newest first.
    /// </summary>
    /// <param name="userId">User identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Tasks owned by the user.</returns>
    Task<IReadOnlyList<TaskDto>> GetAllByUserAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates title, description and status of a task.
    /// </summary>
    /// <param name="taskId">Task identifier.</param>
    /// <param name="request">Update data.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated task.</returns>
    Task<TaskDto> UpdateAsync(Guid taskId, UpdateTaskRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a task.
    /// </summary>
    /// <param name="taskId">Task identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task DeleteAsync(Guid taskId, CancellationToken cancellationToken = default);
}
