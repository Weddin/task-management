using TaskManagement.Infrastructure.Persistence;

namespace TaskManagement.Infrastructure.Repositories;

/// <summary>
/// Supplies the database context to repositories.
/// Repositories are registered as scoped services, so they receive the same context instance
/// within a request and can participate in one transaction.
/// </summary>
public sealed class TaskDbContextProvider
{
    private readonly TaskDbContext _dbContext;

    /// <summary>
    /// Initializes the provider with the scoped context.
    /// </summary>
    /// <param name="dbContext">Scoped database context for the current request.</param>
    public TaskDbContextProvider(TaskDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    /// <summary>
    /// Returns the database context of the current scope.
    /// </summary>
    /// <returns>The scoped context.</returns>
    public TaskDbContext Get() => _dbContext;
}
