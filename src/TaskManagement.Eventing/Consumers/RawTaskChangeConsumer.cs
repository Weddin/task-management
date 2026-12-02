using System.Text.Json;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;
using TaskManagement.Eventing.Configuration;
using TaskManagement.Eventing.Contracts;

namespace TaskManagement.Eventing.Consumers;

/// <summary>
/// Plain RabbitMQ client consumer used by the standalone listener worker when the deployment
/// consumes raw JSON messages, for interoperability with producers that are not MassTransit based.
/// It decodes <see cref="TaskChangedEventPayload"/> with <see cref="TaskChangedEventPayloadParser"/>,
/// reconnects with exponential backoff when the broker or the connection goes down, and routes
/// messages it cannot process (poison messages) to the dead-letter queue by rejecting them
/// without requeue.
/// </summary>
public sealed class RawTaskChangeConsumer : IAsyncDisposable
{
    private static readonly TimeSpan InitialBackoff = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(30);

    private readonly RabbitMqOptions _options;
    private readonly EventTopology _topology;
    private readonly ILogger _logger;

    private IConnection? _connection;
    private IChannel? _channel;
    private int _disposed;

    /// <summary>
    /// Initializes the consumer. No connection is opened here; <see cref="RunAsync"/> owns the
    /// connection lifecycle.
    /// </summary>
    /// <param name="options">RabbitMQ connection options.</param>
    /// <param name="topology">Event topology the consumer declares and consumes from.</param>
    /// <param name="logger">Logger that receives event records.</param>
    public RawTaskChangeConsumer(RabbitMqOptions options, EventTopology topology, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentNullException.ThrowIfNull(logger);

        _options = options;
        _topology = topology;
        _logger = logger;
    }

    /// <summary>
    /// Consumes the event queue until cancellation, reconnecting with exponential backoff after
    /// every connection or channel failure. Returns when cancellation is requested.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Awaitable task.</returns>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var backoff = InitialBackoff;

        while (!cancellationToken.IsCancellationRequested)
        {
            IConnection? connection = null;
            IChannel? channel = null;

            try
            {
                var factory = RabbitMqConnectionFactory.Create(_options, "TaskEventListenerRaw");

                connection = await factory.CreateConnectionAsync(cancellationToken);
                channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

                _connection = connection;
                _channel = channel;

                // Declare the topology (idempotent) so the queue exists with the dead-letter
                // argument even if the producer never started first.
                await _topology.DeclareAsync(channel, cancellationToken);

                await channel.BasicQosAsync(
                    prefetchSize: 0, prefetchCount: (ushort)_options.PrefetchCount, global: false,
                    cancellationToken: cancellationToken);

                var shutdown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

                channel.ChannelShutdownAsync += (_, _) =>
                {
                    shutdown.TrySetResult();

                    return Task.CompletedTask;
                };

                connection.ConnectionShutdownAsync += (_, _) =>
                {
                    shutdown.TrySetResult();

                    return Task.CompletedTask;
                };

                var consumer = new AsyncEventingBasicConsumer(channel);

                consumer.ReceivedAsync += (_, ea) => HandleDeliveryAsync(channel, ea, cancellationToken);

                await channel.BasicConsumeAsync(
                    queue: _topology.Queue, autoAck: false, consumer: consumer,
                    cancellationToken: cancellationToken);

                _logger.LogInformation(
                    "Task event listener started in raw mode on queue {Queue}.",
                    _topology.Queue);

                // The connection worked; a failure after this point starts a fresh backoff cycle.
                backoff = InitialBackoff;

                await Task.WhenAny(shutdown.Task, Task.Delay(Timeout.Infinite, cancellationToken));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (OperationInterruptedException exception)
            {
                _logger.LogError(
                    exception,
                    "RabbitMQ refused the raw consumer declaration. A {Queue} declared earlier with " +
                    "different arguments must be deleted once so it can be re-declared with the dead-letter argument.",
                    _topology.Queue);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "The raw task event consumer failed; reconnecting.");
            }
            finally
            {
                await CloseQuietlyAsync(channel, connection);

                if (ReferenceEquals(_connection, connection))
                {
                    _connection = null;
                    _channel = null;
                }
            }

            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            _logger.LogInformation("Raw task event consumer reconnects in {Delay}.", backoff);

            try
            {
                await Task.Delay(backoff, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            backoff = TimeSpan.FromMilliseconds(Math.Min(backoff.TotalMilliseconds * 2, MaxBackoff.TotalMilliseconds));
        }
    }

    /// <summary>
    /// Processes one delivery: logs a decodable event and acknowledges it; rejects a poison
    /// message without requeue so the broker routes it to the dead-letter queue.
    /// </summary>
    private async Task HandleDeliveryAsync(IChannel channel, BasicDeliverEventArgs ea, CancellationToken cancellationToken)
    {
        try
        {
            var payload = TaskChangedEventPayloadParser.Parse(ea.Body.Span);

            if (payload is null)
            {
                throw new JsonException("The task event body is empty.");
            }

            _logger.LogInformation(
                "Task event {ChangeType}: TaskId={TaskId} UserId={UserId} Title=\"{Title}\" " +
                "Status={StatusChange} CreatedAt={CreatedAt:O} UpdatedAt={UpdatedAt:O} " +
                "EventId={EventId} OccurredAt={OccurredAt:O}",
                payload.ChangeType,
                payload.TaskId,
                payload.UserId,
                payload.Title,
                TaskStatusNames.DescribeChange(payload.PreviousStatus, payload.Status),
                payload.CreatedAt,
                payload.UpdatedAt,
                payload.EventId,
                payload.OccurredAt);

            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken);
        }
        catch (JsonException exception)
        {
            _logger.LogError(
                exception,
                "Poison task event on queue {Queue} (delivery tag {DeliveryTag}) is routed to " +
                "the dead-letter queue {DeadLetterQueue}.",
                _topology.Queue,
                ea.DeliveryTag,
                _topology.DeadLetterQueue);

            await RejectToDeadLetterAsync(channel, ea);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to process a task event on delivery tag {DeliveryTag}.", ea.DeliveryTag);

            await RejectToDeadLetterAsync(channel, ea);
        }
    }

    /// <summary>
    /// Rejects a message without requeue. The queue's <c>x-dead-letter-exchange</c> argument
    /// routes it to the dead-letter exchange and queue declared by <see cref="EventTopology"/>.
    /// </summary>
    private async Task RejectToDeadLetterAsync(IChannel channel, BasicDeliverEventArgs ea)
    {
        try
        {
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Could not reject delivery tag {DeliveryTag}; the message is requeued by the broker on channel recovery.",
                ea.DeliveryTag);
        }
    }

    /// <summary>
    /// Closes channel and connection, ignoring failures: a connection that is already gone does
    /// not need a second close, so repeated closes are safe (idempotent).
    /// </summary>
    private static async Task CloseQuietlyAsync(IChannel? channel, IConnection? connection)
    {
        if (channel is not null)
        {
            try
            {
                await channel.CloseAsync();
            }
            catch (Exception)
            {
                // The channel is already closed or the connection is gone.
            }

            await channel.DisposeAsync();
        }

        if (connection is not null)
        {
            try
            {
                await connection.CloseAsync();
            }
            catch (Exception)
            {
                // The connection is already closed.
            }

            await connection.DisposeAsync();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await CloseQuietlyAsync(_channel, _connection);

        _channel = null;
        _connection = null;
    }
}
