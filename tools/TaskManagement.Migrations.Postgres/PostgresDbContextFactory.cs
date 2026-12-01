using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TaskManagement.Infrastructure.Persistence;

namespace TaskManagement.Migrations.Postgres;

/// <summary>
/// Design-time factory used by the Entity Framework command line tools. It never runs at
/// application start: the runtime configures the context through the composition root.
/// </summary>
public sealed class PostgresDbContextFactory : IDesignTimeDbContextFactory<TaskDbContext>
{
    /// <summary>
    /// Builds the context the EF tools inspect when they add or apply a migration.
    /// Credentials are read from the environment, the same way the applications read them;
    /// the fallback is only enough to inspect the model, not to connect to a real server.
    /// </summary>
    /// <param name="args">Arguments passed by the EF tools.</param>
    /// <returns>Database context configured for the PostgreSQL provider.</returns>
    public TaskDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__postgres")
            ?? "Host=localhost;Port=5433;Database=taskmanager;Username=postgres";

        var options = new DbContextOptionsBuilder<TaskDbContext>()
            .UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsAssembly("TaskManagement.Migrations.Postgres"));

        return new TaskDbContext(options.Options);
    }
}
