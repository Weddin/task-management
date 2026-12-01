using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace TaskManagement.Eventing.Configuration;

/// <summary>
/// Declares the task event topology when the process starts. The producer needs it as much as the
/// listener does: without the exchange, the queue and the binding, events published before the
/// listener has ever run are unroutable and lost. The hosted service is registered before the bus,
/// so the first publish happens after the topology exists.
/// </summary>
public sealed class EventTopologyInitializer : IHostedService
{
    /// <summary>Number of declaration attempts before the process gives up and logs an error.</summary>
    public const int MaxAttempts = 8;

    /// <summary>
    /// How long <see cref="StartAsync"/> waits for the first declaration attempt. The grace period
    /// covers a broker that boots after this process (the usual order in a container compose), so
    /// the bus does not publish into a missing exchange while the API already accepts requests.
    /// </summary>
    public static readonly TimeSpan StartupGrace = TimeSpan.FromSeconds(30);

    private readonly ILogger<EventTopologyInitializer> _logger;
    private readonly RabbitMqOptions _options;
    private readonly EventTopology _topology;
    private Task? _declaration;

    /// <summary>
    /// Initializes the initializer.
    /// </summary>
    /// <param name="options">RabbitMQ connection options.</param>
    /// <param name="topology">Topology to declare.</param>
    /// <param name="logger">Logger.</param>
    public EventTopologyInitializer(RabbitMqOptions options, EventTopology topology, ILogger<EventTopologyInitializer> logger)
    {
        _options = options;
        _topology = topology;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _declaration = Task.Run(() => DeclareWithRetryAsync(cancellationToken), cancellationToken);

        // Let the first attempt finish before the bus starts, but never block startup for longer
        // than the grace period: a broker that is still booting is retried in the background.
        await Task.WhenAny(_declaration, Task.Delay(StartupGrace, CancellationToken.None));
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_declaration is null)
        {
            return;
        }

        try
        {
            await _declaration.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // The process is shutting down; the declaration simply did not finish.
        }
    }

    private async Task DeclareWithRetryAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; !cancellationToken.IsCancellationRequested; attempt++)
        {
            try
            {
                await DeclareAsync(cancellationToken);

                _logger.LogInformation(
                    "Declared task event topology: exchange {Exchange}, queue {Queue}, " +
                    "dead-letter exchange {DeadLetterExchange}, dead-letter queue {DeadLetterQueue}.",
                    _topology.Exchange,
                    _topology.Queue,
                    _topology.DeadLetterExchange,
                    _topology.DeadLetterQueue);

                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                if (attempt == MaxAttempts - 1)
                {
                    _logger.LogError(
                        exception,
                        "Task event topology was not declared after {Attempts} attempts. " +
                        "Events published now may be unroutable.",
                        MaxAttempts);

                    return;
                }

                var delay = Backoff(attempt);

                _logger.LogWarning(
                    exception,
                    "Could not declare the task event topology (attempt {Attempt} of {Attempts}); retrying in {Delay}.",
                    attempt + 1,
                    MaxAttempts,
                    delay);

                try
                {
                    await Task.Delay(delay, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    private async Task DeclareAsync(CancellationToken cancellationToken)
    {
        var factory = RabbitMqConnectionFactory.Create(_options, "TaskEventTopologyInitializer");

        try
        {
            await using var connection = await factory.CreateConnectionAsync(cancellationToken);
            await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

            await _topology.DeclareAsync(channel, cancellationToken);
        }
        catch (OperationInterruptedException exception) when (exception.ShutdownReason is not null)
        {
            _logger.LogError(
                exception,
                "RabbitMQ refused the topology declaration. A {Exchange} or {Queue} declared earlier with " +
                "different arguments must be deleted once before the new topology can be declared.",
                _topology.Exchange,
                _topology.Queue);

            throw;
        }
    }

    private static TimeSpan Backoff(int attempt)
    {
        var delay = TimeSpan.FromSeconds(Math.Pow(2, Math.Min(attempt, 5)));

        return delay > TimeSpan.FromSeconds(30) ? TimeSpan.FromSeconds(30) : delay;
    }
}
