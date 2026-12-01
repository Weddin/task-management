using Microsoft.EntityFrameworkCore;
using TaskManagement.Core.Entities;
using TaskManagement.Core.Exceptions;
using TaskManagement.Core.Repositories;
using TaskManagement.Infrastructure.Persistence;

namespace TaskManagement.Infrastructure.Repositories;

/// <summary>
/// EF Core implementation of <see cref="ITaskRepository"/>. Works against the PostgreSQL provider
/// the composition root configures, so the application layer is independent from the database engine.
/// </summary>
public sealed class EfTaskRepository : ITaskRepository
{
    private readonly TaskDbContextProvider _contextProvider;

    /// <summary>
    /// Initializes the repository.
    /// </summary>
    /// <param name="contextProvider">Factory that supplies a scoped database context.</param>
    public EfTaskRepository(TaskDbContextProvider contextProvider)
    {
        _contextProvider = contextProvider;
    }

    /// <inheritdoc />
    public async System.Threading.Tasks.Task AddAsync(TaskItem task, CancellationToken cancellationToken = default)
    {
        var dbContext = _contextProvider.Get();
        dbContext.Tasks.Add(task);

        await SaveChangesAsync(dbContext, task.Id, cancellationToken);
    }

    /// <inheritdoc />
    // The entity is returned tracked: a subsequent UpdateAsync in the same scope must reuse the
    // values this read captured as the original row version, otherwise the optimistic concurrency
    // check compares the entity against itself and always reports a conflict.
    public async Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => await _contextProvider.Get().Tasks
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<TaskItem>> GetAllByUserAsync(Guid userId, CancellationToken cancellationToken = default)
        => await _contextProvider.Get().Tasks.AsNoTracking()
            .Where(item => item.UserId == userId)
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async System.Threading.Tasks.Task UpdateAsync(TaskItem task, CancellationToken cancellationToken = default)
    {
        var dbContext = _contextProvider.Get();
        dbContext.Tasks.Update(task);

        await SaveChangesAsync(dbContext, task.Id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var dbContext = _contextProvider.Get();
        var task = await dbContext.Tasks.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (task is null)
        {
            return false;
        }

        dbContext.Tasks.Remove(task);

        await SaveChangesAsync(dbContext, id, cancellationToken);

        return true;
    }

    /// <summary>
    /// Commits the pending changes and translates a concurrency conflict into a domain-level
    /// failure so callers never see provider specific exceptions.
    /// </summary>
    private static async System.Threading.Tasks.Task SaveChangesAsync(
        TaskDbContext dbContext,
        Guid taskId,
        CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new TaskConcurrencyException(taskId, exception);
        }
    }
}
