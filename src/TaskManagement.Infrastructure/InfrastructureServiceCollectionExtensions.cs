using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TaskManagement.Core.Repositories;
using TaskManagement.Infrastructure.Persistence;
using TaskManagement.Infrastructure.Repositories;

namespace TaskManagement.Infrastructure;

/// <summary>
/// Composition-root helper for the persistence layer. PostgreSQL is the only supported
/// database, so the connection string and the migration assembly are the only choices left.
/// </summary>
public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>Name of the PostgreSQL provider and of its connection string key.</summary>
    public const string PostgresProvider = "postgres";

    /// <summary>Configuration key that selects the assembly storing migrations.</summary>
    public const string MigrationAssemblyKey = "Persistence:MigrationsAssembly";

    /// <summary>Configuration key that toggles EF Core sensitive data logging.</summary>
    public const string LogSensitiveDataKey = "Persistence:LogSensitiveData";

    /// <summary>
    /// Registers the PostgreSQL database context and the EF Core task repository.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="InvalidOperationException">The connection string is missing.</exception>
    public static IServiceCollection AddTaskPersistence(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Credentials are never stored in the committed settings files: they come from the
        // environment (docker-compose sets them) or from dotnet user-secrets during local development.
        var connectionString = configuration[$"ConnectionStrings:{PostgresProvider}"];

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string 'ConnectionStrings:{PostgresProvider}' is not configured. " +
                $"Set the {PostgresProvider} connection string through the environment variable " +
                "\"ConnectionStrings__postgres\" or through dotnet user-secrets.");
        }

        var migrationsAssembly = configuration[MigrationAssemblyKey];

        services.AddDbContext<TaskDbContext>(options =>
        {
            options.UseNpgsql(connectionString, npgsql =>
            {
                npgsql.EnableRetryOnFailure();

                if (!string.IsNullOrWhiteSpace(migrationsAssembly))
                {
                    npgsql.MigrationsAssembly(migrationsAssembly);
                }
            });

            options.EnableSensitiveDataLogging(
                configuration.GetSection(LogSensitiveDataKey).Value == "true");
        });

        services.AddScoped<TaskDbContextProvider>();
        services.AddScoped<ITaskRepository, EfTaskRepository>();

        return services;
    }
}
