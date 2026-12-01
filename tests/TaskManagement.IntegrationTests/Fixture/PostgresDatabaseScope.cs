using TaskManagement.Infrastructure.Persistence;
using TaskManagement.Infrastructure.Repositories;

namespace TaskManagement.IntegrationTests.Fixture;

/// <summary>
/// One unit of work against the test PostgreSQL database: a database context and the repository that
/// uses it. A test that needs a second concurrent writer opens a second scope, which is exactly what
/// two parallel HTTP requests do inside the API.
/// </summary>
public sealed class PostgresDatabaseScope : IAsyncDisposable
{
    /// <summary>
    /// Initializes the scope with its own context.
    /// </summary>
    /// <param name="dbContext">Database context of this scope.</param>
    public PostgresDatabaseScope(TaskDbContext dbContext)
    {
        DbContext = dbContext;
        Repository = new EfTaskRepository(new TaskDbContextProvider(dbContext));
    }

    /// <summary>Database context of this scope.</summary>
    public TaskDbContext DbContext { get; }

    /// <summary>Repository bound to <see cref="DbContext"/>.</summary>
    public EfTaskRepository Repository { get; }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await DbContext.DisposeAsync();
}
