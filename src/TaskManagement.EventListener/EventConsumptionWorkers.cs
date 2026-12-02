using TaskManagement.Eventing.Configuration;
using TaskManagement.Eventing.Consumers;

/// <summary>
/// MassTransit based listener: the bus is started by MassTransit's own hosted service,
/// this worker only reports that consumption is active and keeps the process alive.
/// </summary>
internal sealed class EventListenerWorker : IHostedService
{
    private readonly ILogger<EventListenerWorker> _logger;

    /// <summary>
    /// Initializes the worker.
    /// </summary>
    /// <param name="logger">Logger.</param>
    public EventListenerWorker(ILogger<EventListenerWorker> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Task event listener started in MassTransit mode.");

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Task event listener stopped.");

        return Task.CompletedTask;
    }
}

/// <summary>
/// Raw RabbitMQ listener: consumes the durable task event queue with the plain client,
/// for producers that publish JSON directly. The consumer itself reconnects with backoff,
/// so the worker only owns its lifecycle.
/// </summary>
internal sealed class RawEventListenerWorker : IHostedService
{
    private readonly ILogger<RawEventListenerWorker> _logger;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly RawTaskChangeConsumer _consumer;
    private Task? _run;

    /// <summary>
    /// Initializes the worker.
    /// </summary>
    /// <param name="options">RabbitMQ options.</param>
    /// <param name="topology">Event topology to declare and consume from.</param>
    /// <param name="logger">Logger.</param>
    public RawEventListenerWorker(RabbitMqOptions options, EventTopology topology, ILogger<RawEventListenerWorker> logger)
    {
        _logger = logger;
        _consumer = new RawTaskChangeConsumer(options, topology, logger);
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        // The consumer retries on its own, so the host is not blocked by a broker that is down.
        _run = Task.Run(() => _consumer.RunAsync(_cancellation.Token), CancellationToken.None);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _cancellation.Cancel();

        if (_run is not null)
        {
            await _run.WaitAsync(cancellationToken);
        }

        await _consumer.DisposeAsync();

        _logger.LogInformation("Task event listener stopped.");
    }
}
