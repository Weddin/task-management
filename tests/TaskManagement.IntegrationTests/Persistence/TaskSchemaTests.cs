using FluentAssertions;
using Npgsql;
using TaskManagement.IntegrationTests.Fixture;

namespace TaskManagement.IntegrationTests.Persistence;

/// <summary>
/// Checks the schema the EF Core migrations really produce in PostgreSQL. These assertions are the
/// reason the suite runs against a real PostgreSQL server instead of the in-memory provider the unit
/// tests use.
/// </summary>
[Collection(IntegrationTestCollection.Name)]
public class TaskSchemaTests
{
    private readonly IntegrationTestFixture _fixture;

    /// <summary>
    /// Initializes the tests with the shared fixture.
    /// </summary>
    /// <param name="fixture">Shared integration fixture.</param>
    public TaskSchemaTests(IntegrationTestFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Migrations_HaveCreatedTheTasksTableWithTheExpectedColumns()
    {
        var columns = await ReadColumnNamesAsync();

        columns.Should().Contain([
            "Id", "Title", "Description", "Status", "UserId", "CreatedAt", "UpdatedAt", "Version"]);
    }

    [Fact]
    public async Task VersionColumn_IsDeclaredAsIntegerInPostgres()
    {
        var dataType = await ReadColumnTypeAsync("Version");

        dataType.Should().Be("integer");
    }

    [Fact]
    public async Task StatusColumn_IsDeclaredAsIntegerInPostgres()
    {
        var dataType = await ReadColumnTypeAsync("Status");

        dataType.Should().Be("integer");
    }

    [Fact]
    public async Task CreatedAtAndUpdatedAtColumns_AreTimestampsWithTimeZoneInPostgres()
    {
        (await ReadColumnTypeAsync("CreatedAt")).Should().Be("timestamp with time zone");
        (await ReadColumnTypeAsync("UpdatedAt")).Should().Be("timestamp with time zone");
    }

    [Fact]
    public async Task IdColumn_IsDeclaredAsUuidInPostgres()
    {
        (await ReadColumnTypeAsync("Id")).Should().Be("uuid");
    }

    private async Task<string?> ReadColumnTypeAsync(string columnName)
    {
        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();

        command.CommandText =
            "SELECT data_type FROM information_schema.columns " +
            "WHERE table_name = 'tasks' AND column_name = @column";

        command.Parameters.AddWithValue("@column", columnName);

        var result = await command.ExecuteScalarAsync();

        return result as string;
    }

    private async Task<IReadOnlyList<string>> ReadColumnNamesAsync()
    {
        await using var connection = OpenConnection();
        await using var command = connection.CreateCommand();

        command.CommandText =
            "SELECT column_name FROM information_schema.columns " +
            "WHERE table_name = 'tasks' ORDER BY ordinal_position";

        var columns = new List<string>();

        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            columns.Add(reader.GetString(0));
        }

        return columns;
    }

    private NpgsqlConnection OpenConnection()
    {
        var connection = new NpgsqlConnection(_fixture.PostgresConnectionString);

        connection.Open();

        return connection;
    }
}
