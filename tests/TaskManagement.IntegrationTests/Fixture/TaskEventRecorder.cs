using System.Threading.Channels;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskManagement.IntegrationTests.Fixture;

/// <summary>
/// Raw RabbitMQ consumer that records the messages of the durable task event queue and acknowledges
/// them. A test starts a recorder, performs its HTTP call and then waits for the event that refers to
/// the task it just changed, so no test depends on a fixed delay.
/// </summary>
public sealed class TaskEventRecorder : IAsyncDisposable
{
    private readonly IConnection _connection;
    private readonly IChannel _channel;
    private readonly string _queueName;
    private readonly Channel<TaskEventMessage> _messages = Channel.CreateUnbounded<TaskEventMessage>();
    private readonly List<TaskEventMessage> _received = [];

    private TaskEventRecorder(IConnection connection, IChannel channel, string queueName)
    {
        _connection = connection;
        _channel = channel;
        _queueName = queueName;
    }

    /// <summary>Every message this recorder has read from the queue, for diagnostics.</summary>
    public IReadOnlyList<TaskEventMessage> Received => _received;

    /// <summary>
    /// Connects to the broker and starts consuming the queue.
    /// </summary>
    /// <param name="host">Broker host.</param>
    /// <param name="port">AMQP port.</param>
    /// <param name="userName">Local test user.</param>
    /// <param name="password">Local test password.</param>
    /// <param name="virtualHost">Virtual host.</param>
    /// <param name="queueName">Queue to consume.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Awaitable task with the running recorder.</returns>
    public static async Task<TaskEventRecorder> CreateAsync(
        string host,
        int port,
        string userName,
        string password,
        string virtualHost,
        string queueName,
        CancellationToken cancellationToken = default)
    {
        var factory = new ConnectionFactory
        {
            HostName = host,
            Port = port,
            UserName = userName,
            Password = password,
            VirtualHost = virtualHost,
            ClientProvidedName = "TaskManagementIntegrationTestRecorder"
        };

        var connection = await factory.CreateConnectionAsync(cancellationToken);

        try
        {
            var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
            var recorder = new TaskEventRecorder(connection, channel, queueName);

            await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 10, global: false, cancellationToken);

            var consumer = new AsyncEventingBasicConsumer(channel);

            consumer.ReceivedAsync += async (_, eventArgs) =>
            {
                var message = TaskEventMessage.Parse(System.Text.Encoding.UTF8.GetString(eventArgs.Body.ToArray()));

                recorder._received.Add(message);
                recorder._messages.Writer.TryWrite(message);

                await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false, CancellationToken.None);
            };

            await channel.BasicConsumeAsync(
                queue: queueName,
                autoAck: false,
                consumer: consumer,
                cancellationToken: cancellationToken);

            return recorder;
        }
        catch
        {
            await connection.DisposeAsync();

            throw;
        }
    }

    /// <summary>
    /// Waits until a recorded message satisfies the predicate.
    /// </summary>
    /// <param name="match">Predicate the wanted message has to satisfy.</param>
    /// <param name="timeout">Longest time to wait.</param>
    /// <returns>The matching message, or <see langword="null"/> when the wait timed out.</returns>
    public async Task<TaskEventMessage?> WaitForAsync(Func<TaskEventMessage, bool> match, TimeSpan timeout)
    {
        using var timeoutToken = new CancellationTokenSource(timeout);

        try
        {
            while (true)
            {
                var message = await _messages.Reader.ReadAsync(timeoutToken.Token);

                if (match(message))
                {
                    return message;
                }
            }
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _channel.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
