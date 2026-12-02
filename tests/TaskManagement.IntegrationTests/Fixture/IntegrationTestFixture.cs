using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using RabbitMQ.Client;
using TaskManagement.Infrastructure.Persistence;

namespace TaskManagement.IntegrationTests.Fixture;

/// <summary>
/// Shared infrastructure of the integration test suite.
/// <list type="bullet">
/// <item>
/// It makes sure the isolated containers of <c>docker-compose.test.yml</c> are running: when the
/// PostgreSQL and the RabbitMQ ports are already reachable nothing is started, otherwise the fixture
/// runs <c>docker compose -f docker-compose.test.yml up -d --wait</c> in the repository root and
/// waits until both health-checked services accept connections. Either way the suite talks to the
/// same fixed host and port, so a run is deterministic. Those host ports are published on the
/// loopback interface only and use their own credentials, so the test infrastructure cannot be
/// reached from another machine and cannot be confused with the development stack.
/// </item>
/// <item>
/// It applies the EF Core migrations of <c>TaskManagement.Migrations.Postgres</c> once and clears the
/// task table, so every run starts from the same schema and the same empty data set.
/// </item>
/// <item>It owns a single <see cref="WebApplicationFactory{Program}"/> that runs the real API against
/// the test database and the test broker.</item>
/// <item>
/// It declares the durable task event queue, its dead-letter pair, and the binding to the task event
/// exchange before the API host starts, using the same names and arguments the API declares so neither
/// side conflicts with the other (406 PRECONDITION_FAILED). The queue is then purged, so a test can
/// only see the events its own HTTP call produced.
/// </item>
/// </list>
/// Tests share this fixture through <see cref="IntegrationTestCollection"/>, which also makes them
/// run one after another. Each test uses its own <see cref="Guid"/> user identifier and its own
/// tasks, so tests never interfere with each other.
/// </summary>
public sealed class IntegrationTestFixture : IDisposable
{
    /// <summary>Host of the test PostgreSQL container.</summary>
    public const string PostgresHost = "localhost";

    /// <summary>Host port of the test PostgreSQL container, see docker-compose.test.yml.</summary>
    public const int PostgresPort = 5434;

    /// <summary>Test database name.</summary>
    public const string PostgresDatabase = "taskmanager_it";

    /// <summary>Local test credential of the test database.</summary>
    public const string PostgresUser = "task_mgmt_it";

    /// <summary>Local test credential of the test database.</summary>
    public const string PostgresPassword = "task_mgmt_it_test_only";

    /// <summary>Host of the test RabbitMQ container.</summary>
    public const string RabbitMqHost = "localhost";

    /// <summary>AMQP port of the test RabbitMQ container, see docker-compose.test.yml.</summary>
    public const int RabbitMqPort = 5673;

    /// <summary>Management HTTP port of the test RabbitMQ container, see docker-compose.test.yml.</summary>
    public const int RabbitMqManagementPort = 15673;

    /// <summary>Local test credential of the test broker.</summary>
    public const string RabbitMqUser = "task_mgmt_it";

    /// <summary>Local test credential of the test broker.</summary>
    public const string RabbitMqPassword = "task_mgmt_it_test_only";

    /// <summary>Virtual host the API and the tests share.</summary>
    public const string RabbitMqVirtualHost = "/";

    /// <summary>Name of the durable fanout exchange task events are published to.</summary>
    public const string EventExchange = "task-events";

    /// <summary>Name of the durable queue that stores task change events.</summary>
    public const string EventQueue = "task-events";

    /// <summary>Name of the dead-letter exchange of the event queue.</summary>
    public const string DeadLetterExchange = "task-events-dlx";

    /// <summary>Name of the dead-letter queue of the event queue.</summary>
    public const string DeadLetterQueue = "task-events-dlq";

    /// <summary>Assembly that stores the EF Core migrations the fixture applies.</summary>
    public const string MigrationsAssembly = "TaskManagement.Migrations.Postgres";

    private static readonly TimeSpan PortWaitTimeout = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan ComposeTimeout = TimeSpan.FromMinutes(5);

    private readonly string _repositoryRoot;
    private readonly HttpClient _managementClient;
    private WebApplicationFactory<Program>? _apiFactory;

    /// <summary>
    /// Prepares the test infrastructure. The work runs eagerly and synchronously so that a cold start
    /// (containers still pulling images) is not limited by a test framework timeout.
    /// </summary>
    public IntegrationTestFixture()
    {
        _repositoryRoot = FindRepositoryRoot();
        _managementClient = CreateManagementClient();

        try
        {
            InitializeAsync().GetAwaiter().GetResult();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Connection string of the test database.</summary>
    public string PostgresConnectionString { get; private set; } = string.Empty;

    /// <summary>
    /// Creates an HTTP client bound to the single API instance the fixture runs.
    /// </summary>
    /// <returns>HTTP client for the API under test.</returns>
    public HttpClient CreateHttpClient()
    {
        var factory = _apiFactory ?? throw new InvalidOperationException("The API host is not started.");

        return factory.CreateClient();
    }

    /// <summary>
    /// Opens an independent unit of work against the test database: one context plus the repository
    /// that uses it. Each test owns its own scope, which is how a second concurrent writer is simulated.
    /// </summary>
    /// <returns>A disposable database scope.</returns>
    public PostgresDatabaseScope CreateDatabaseScope()
    {
        var options = new DbContextOptionsBuilder<TaskDbContext>()
            .UseNpgsql(
                PostgresConnectionString,
                npgsql => npgsql.EnableRetryOnFailure().MigrationsAssembly(MigrationsAssembly))
            .Options;

        return new PostgresDatabaseScope(new TaskDbContext(options));
    }

    /// <summary>
    /// Starts a consumer that records the raw messages of the durable task event queue.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Awaitable task with the running recorder.</returns>
    public async Task<TaskEventRecorder> CreateEventRecorderAsync(CancellationToken cancellationToken = default)
        => await TaskEventRecorder.CreateAsync(
            RabbitMqHost,
            RabbitMqPort,
            RabbitMqUser,
            RabbitMqPassword,
            RabbitMqVirtualHost,
            EventQueue,
            cancellationToken);

    /// <inheritdoc />
    public void Dispose()
    {
        _apiFactory?.Dispose();
        _managementClient.Dispose();
    }

    private async Task InitializeAsync()
    {
        PostgresConnectionString =
            $"Host={PostgresHost};Port={PostgresPort};Database={PostgresDatabase};" +
            $"Username={PostgresUser};Password={PostgresPassword}";

        await EnsureContainersRunningAsync();

        await ApplyMigrationsAsync();

        // The queue and its binding are declared before the API host starts, so the topology the API
        // publishes into already exists when the first event is produced.
        await DeclareEventTopologyAsync();
        await StartApiHostAsync();
        await PurgeEventQueueAsync();
    }

    /// <summary>
    /// Walks up from the test assembly until the directory that holds the test compose file, which is
    /// the repository root the compose command has to run in.
    /// </summary>
    /// <returns>Absolute path of the repository root.</returns>
    /// <exception cref="InvalidOperationException">The repository root was not found.</exception>
    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "docker-compose.test.yml")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            "Could not find docker-compose.test.yml above the test assembly, so the test " +
            "infrastructure cannot be located.");
    }

    private static HttpClient CreateManagementClient()
    {
        var client = new HttpClient
        {
            BaseAddress = new Uri($"http://{PostgresHost}:{RabbitMqManagementPort}/")
        };

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{RabbitMqUser}:{RabbitMqPassword}")));

        return client;
    }

    private async Task EnsureContainersRunningAsync()
    {
        var postgresUp = await IsPortOpenAsync(PostgresHost, PostgresPort);
        var rabbitMqUp = await IsPortOpenAsync(RabbitMqHost, RabbitMqPort);

        if (!postgresUp || !rabbitMqUp)
        {
            RunComposeUp();
        }

        await WaitForPostgresAsync();
        await WaitForPortAsync(RabbitMqHost, RabbitMqPort);

        // An open AMQP port is not yet a usable broker: right after a container start RabbitMQ accepts
        // the TCP connection and only then completes its own startup, which closes it again. The
        // management HTTP API only answers once the broker is ready, so it is the readiness signal.
        await WaitForRabbitMqManagementAsync();
    }

    private async Task WaitForRabbitMqManagementAsync()
    {
        var deadline = DateTime.UtcNow + PortWaitTimeout;

        while (DateTime.UtcNow < deadline)
        {
            try
            {
                using var response = await _managementClient.GetAsync("api/overview");

                if (response.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
                // The management listener is not answering yet. TaskTimeoutException derives from it.
            }

            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        throw new InvalidOperationException(
            $"The RabbitMQ management API at {RabbitMqHost}:{RabbitMqManagementPort} did not become " +
            $"ready within {PortWaitTimeout.TotalSeconds} seconds.");
    }

    /// <summary>
    /// Waits until a PostgreSQL connection can actually be opened, which is later than the point where
    /// the container port starts accepting connections.
    /// </summary>
    /// <returns>Awaitable task.</returns>
    private async Task WaitForPostgresAsync()
    {
        var deadline = DateTime.UtcNow + PortWaitTimeout;
        Exception? lastError = null;

        while (DateTime.UtcNow < deadline)
        {
            try
            {
                await using var connection = new NpgsqlConnection(PostgresConnectionString);

                await connection.OpenAsync();

                return;
            }
            catch (Exception exception) when (exception is NpgsqlException or SocketException)
            {
                lastError = exception;
            }

            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        throw new InvalidOperationException(
            $"PostgreSQL at {PostgresHost}:{PostgresPort} did not accept a connection within " +
            $"{PortWaitTimeout.TotalSeconds} seconds.",
            lastError);
    }

    private void RunComposeUp()
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "docker",
            WorkingDirectory = _repositoryRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        foreach (var argument in new[] { "compose", "-f", "docker-compose.test.yml", "up", "-d", "--wait" })
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Could not start the docker process.");

            if (!process.WaitForExit((int)ComposeTimeout.TotalMilliseconds))
            {
                process.Kill(entireProcessTree: true);

                throw new InvalidOperationException(
                    $"docker compose did not finish within {ComposeTimeout.TotalSeconds} seconds.");
            }

            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    "docker compose -f docker-compose.test.yml up -d --wait failed " +
                    $"with exit code {process.ExitCode}:\n{process.StandardError.ReadToEnd()}");
            }
        }
        catch (Exception exception) when (exception is not InvalidOperationException)
        {
            throw new InvalidOperationException(
                "The integration test infrastructure could not be started. Start it manually with " +
                "\"docker compose -f docker-compose.test.yml up -d --wait\" and make sure Docker is " +
                "available on PATH.",
                exception);
        }
    }

    private static async Task<bool> IsPortOpenAsync(string host, int port)
    {
        try
        {
            using var client = new TcpClient();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));

            await client.ConnectAsync(host, port, timeout.Token);

            return true;
        }
        catch (SocketException)
        {
            return false;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private static async Task WaitForPortAsync(string host, int port)
    {
        var deadline = DateTime.UtcNow + PortWaitTimeout;

        while (DateTime.UtcNow < deadline)
        {
            if (await IsPortOpenAsync(host, port))
            {
                return;
            }

            await Task.Delay(TimeSpan.FromSeconds(2));
        }

        throw new InvalidOperationException(
            $"Nothing listens on {host}:{port}. Start the test infrastructure with " +
            "\"docker compose -f docker-compose.test.yml up -d --wait\".");
    }

    private async Task ApplyMigrationsAsync()
    {
        await using var scope = CreateDatabaseScope();

        // Migration DDL must not run inside the retrying execution strategy the provider enables for
        // data access: a retried CREATE TABLE aborts with "relation already exists".
        var strategy = new NonRetryingExecutionStrategy(scope.DbContext);
        await strategy.ExecuteAsync(() => scope.DbContext.Database.MigrateAsync());

        await TruncateTasksAsync();
    }

    /// <summary>
    /// Empties the task table with a plain Npgsql command, so a test run always starts from the same
    /// empty data set.
    /// </summary>
    /// <returns>Awaitable task.</returns>
    private async Task TruncateTasksAsync()
    {
        await using var connection = new NpgsqlConnection(PostgresConnectionString);

        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = "TRUNCATE TABLE \"tasks\" RESTART IDENTITY";

        await command.ExecuteNonQueryAsync();
    }

    private async Task StartApiHostAsync()
    {
        // Environment variables sit above the committed app settings in the configuration order, so
        // they are the reliable way to point the real API host at the test containers.
        foreach (var setting in ApiSettings())
        {
            Environment.SetEnvironmentVariable(setting.Key, setting.Value);
        }

        _apiFactory = new WebApplicationFactory<Program>();

        using var client = _apiFactory.CreateClient();
        using var response = await client.GetAsync("/health");

        response.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// Environment variable names and values that replace the placeholder values of the committed
    /// app settings: the test database, the test broker, no OTLP exporter, no Swagger.
    /// </summary>
    /// <returns>Configuration values in their environment variable form.</returns>
    private IReadOnlyDictionary<string, string?> ApiSettings() => new Dictionary<string, string?>
    {
        ["ConnectionStrings__postgres"] = PostgresConnectionString,
        ["Persistence__MigrationsAssembly"] = MigrationsAssembly,
        ["RabbitMq__Host"] = RabbitMqHost,
        ["RabbitMq__Port"] = RabbitMqPort.ToString(CultureInfo.InvariantCulture),
        ["RabbitMq__Username"] = RabbitMqUser,
        ["RabbitMq__Password"] = RabbitMqPassword,
        ["RabbitMq__VirtualHost"] = RabbitMqVirtualHost,
        ["RabbitMq__EventQueue"] = EventQueue,
        // The suite reads the events back from the queue, so it pins the queue transport: the synchronous
        // transport would make these tests depend on a listener process the suite does not run.
        ["TaskEvents__Transport"] = "Queue",
        ["OpenTelemetry__OtlpEndpoint"] = string.Empty,
        ["OpenApi__EnableSwagger"] = "false",
        ["Serilog__MinimumLevel__Default"] = "Warning"
    };

    private async Task DeclareEventTopologyAsync()
    {
        await WithChannelAsync(async channel =>
        {
            // Entities the API may already have declared are left untouched: re-declaring an existing
            // exchange or queue with different arguments would close the channel.
            if (!await ManagementEntityExistsAsync("exchanges", EventExchange))
            {
                await channel.ExchangeDeclareAsync(
                    EventExchange, ExchangeType.Fanout, durable: true, autoDelete: false);
            }

            if (!await ManagementEntityExistsAsync("queues", EventQueue))
            {
                await channel.QueueDeclareAsync(
                    EventQueue,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    arguments: new Dictionary<string, object?> { ["x-dead-letter-exchange"] = DeadLetterExchange });
            }

            if (!await ManagementEntityExistsAsync("exchanges", DeadLetterExchange))
            {
                await channel.ExchangeDeclareAsync(
                    DeadLetterExchange, ExchangeType.Fanout, durable: true, autoDelete: false);
            }

            if (!await ManagementEntityExistsAsync("queues", DeadLetterQueue))
            {
                await channel.QueueDeclareAsync(
                    DeadLetterQueue, durable: true, exclusive: false, autoDelete: false);
            }

            await channel.QueueBindAsync(EventQueue, EventExchange, routingKey: string.Empty);
        });
    }

    private async Task<bool> ManagementEntityExistsAsync(string kind, string name)
    {
        using var response = await _managementClient.GetAsync(
            $"api/{kind}/{Uri.EscapeDataString(RabbitMqVirtualHost)}/{Uri.EscapeDataString(name)}");

        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return false;
        }

        response.EnsureSuccessStatusCode();

        return true;
    }

    private async Task PurgeEventQueueAsync()
    {
        await WithChannelAsync(channel => channel.QueuePurgeAsync(EventQueue));
    }

    /// <summary>
    /// Opens a short-lived connection and channel, hands them to the caller and closes both afterwards.
    /// </summary>
    /// <param name="action">Work to run on the channel.</param>
    /// <returns>Awaitable task.</returns>
    private static async Task WithChannelAsync(Func<IChannel, Task> action)
    {
        var factory = new ConnectionFactory
        {
            HostName = RabbitMqHost,
            Port = RabbitMqPort,
            UserName = RabbitMqUser,
            Password = RabbitMqPassword,
            VirtualHost = RabbitMqVirtualHost,
            ClientProvidedName = "TaskManagementIntegrationTestFixture"
        };

        await using var connection = await factory.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();

        await action(channel);
    }
}
