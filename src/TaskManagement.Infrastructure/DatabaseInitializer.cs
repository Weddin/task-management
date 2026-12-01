using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TaskManagement.Infrastructure.Persistence;

namespace TaskManagement.Infrastructure;

/// <summary>
/// Applies pending EF Core migrations at startup so a fresh environment (local run or
/// docker compose) is usable without a manual migration step.
/// </summary>
public sealed class DatabaseInitializer : IHostedService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<DatabaseInitializer> _logger;

    /// <summary>
    /// Initializes the initializer.
    /// </summary>
    /// <param name="serviceProvider">Root service provider used to resolve a scoped context.</param>
    /// <param name="logger">Logger.</param>
    public DatabaseInitializer(IServiceProvider serviceProvider, ILogger<DatabaseInitializer> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TaskDbContext>();

        if (!dbContext.Database.IsRelational())
        {
            return;
        }

        // Migration DDL must not run inside the retrying execution strategy the provider
        // enables for data access: a retried CREATE TABLE aborts with "relation already exists".
        var strategy = new NonRetryingExecutionStrategy(dbContext);
        await strategy.ExecuteAsync(() => dbContext.Database.MigrateAsync(cancellationToken));

        _logger.LogInformation("Database migrations applied.");
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
