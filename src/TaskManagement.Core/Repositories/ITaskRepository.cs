using System.Threading.Tasks;
using TaskManagement.Core.Entities;

namespace TaskManagement.Core.Repositories;

/// <summary>
/// Storage abstraction for tasks. The application layer depends on this interface
/// instead of EF Core types (Dependency Inversion).
/// </summary>
public interface ITaskRepository
{
    /// <summary>
    /// Persists a new task.
    /// </summary>
    /// <param name="task">Task to add.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task AddAsync(TaskItem task, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads a task by identifier.
    /// </summary>
    /// <param name="id">Task identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The task, or <see langword="null"/> when it does not exist.</returns>
    Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads all tasks of a user, newest first.
    /// </summary>
    /// <param name="userId">User identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Tasks owned by the user.</returns>
    Task<IReadOnlyList<TaskItem>> GetAllByUserAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists changes of an existing task.
    /// </summary>
    /// <param name="task">Task to update.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task UpdateAsync(TaskItem task, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a task.
    /// </summary>
    /// <param name="id">Task identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><see langword="true"/> when the task existed and was deleted.</returns>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
