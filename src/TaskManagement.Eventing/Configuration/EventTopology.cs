using MassTransit;
using RabbitMQ.Client;

namespace TaskManagement.Eventing.Configuration;

/// <summary>
/// The RabbitMQ topology that carries task events: a durable fanout exchange, the durable queue
/// bound to it, and the dead-letter exchange/queue pair that keeps messages no consumer can
/// process. Names are derived from <see cref="RabbitMqOptions"/>, including
/// <see cref="RabbitMqOptions.EndpointPrefix"/>, so the producer and the listener always use the
/// same names.
/// </summary>
public sealed record EventTopology
{
    /// <summary>Queue argument that sends rejected messages to the dead-letter exchange.</summary>
    public const string DeadLetterExchangeArgument = "x-dead-letter-exchange";

    /// <summary>Fanout exchange task events are published to.</summary>
    public required string Exchange { get; init; }

    /// <summary>Durable queue that stores task change events.</summary>
    public required string Queue { get; init; }

    /// <summary>Exchange that receives messages rejected without requeue.</summary>
    public required string DeadLetterExchange { get; init; }

    /// <summary>Queue that keeps messages rejected without requeue.</summary>
    public required string DeadLetterQueue { get; init; }

    /// <summary>
    /// Builds the topology names from the configured options.
    /// </summary>
    /// <param name="options">RabbitMQ options.</param>
    /// <returns>The prefixed topology names.</returns>
    public static EventTopology From(RabbitMqOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return new EventTopology
        {
            Exchange = ApplyPrefix(options.EndpointPrefix, options.EventExchange),
            Queue = ApplyPrefix(options.EndpointPrefix, options.EventQueue),
            DeadLetterExchange = ApplyPrefix(options.EndpointPrefix, options.DeadLetterExchange),
            DeadLetterQueue = ApplyPrefix(options.EndpointPrefix, options.DeadLetterQueue)
        };
    }

    /// <summary>
    /// Applies the endpoint prefix to a single entity name. A name that already carries the prefix
    /// is returned unchanged, so a prefix is never applied twice.
    /// </summary>
    /// <param name="prefix">Configured prefix, may be empty.</param>
    /// <param name="name">Entity name without a prefix.</param>
    /// <returns>The entity name as it is declared on the broker.</returns>
    public static string ApplyPrefix(string? prefix, string name)
    {
        if (string.IsNullOrWhiteSpace(prefix))
        {
            return name;
        }

        return name.StartsWith(prefix, StringComparison.Ordinal) ? name : prefix + name;
    }

    /// <summary>
    /// Queue arguments every side must use when it declares <see cref="Queue"/>, so that the
    /// producer, the MassTransit listener and the raw listener declare the identical queue.
    /// </summary>
    /// <returns>The dead-letter argument of the event queue.</returns>
    public IDictionary<string, object?> QueueArguments =>
        new Dictionary<string, object?> { [DeadLetterExchangeArgument] = DeadLetterExchange };

    /// <summary>
    /// Applies the same names and arguments to a MassTransit queue configurator, so the topology
    /// MassTransit declares matches <see cref="DeclareAsync"/>. Used for both the receive endpoint
    /// and the publish topology queue binding.
    /// </summary>
    /// <param name="queue">Queue configurator of a MassTransit endpoint or topology specification.</param>
    public void ConfigureQueue(IRabbitMqQueueConfigurator queue)
    {
        ArgumentNullException.ThrowIfNull(queue);

        queue.Durable = true;
        queue.AutoDelete = false;
        queue.Exclusive = false;
        queue.SetQueueArgument(DeadLetterExchangeArgument, DeadLetterExchange);
    }

    /// <summary>
    /// Declares the whole event topology on an open channel. Declarations are idempotent: calling
    /// them from the producer and from the listener does not duplicate anything, as long as both
    /// sides use the names and arguments of this topology.
    /// </summary>
    /// <param name="channel">Open RabbitMQ channel.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Awaitable task.</returns>
    public async ValueTask DeclareAsync(IChannel channel, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(channel);

        await channel.ExchangeDeclareAsync(
            Exchange, ExchangeType.Fanout, durable: true, autoDelete: false, cancellationToken: cancellationToken);

        await channel.QueueDeclareAsync(
            Queue, durable: true, exclusive: false, autoDelete: false,
            arguments: QueueArguments, cancellationToken: cancellationToken);

        await channel.QueueBindAsync(Queue, Exchange, routingKey: string.Empty, cancellationToken: cancellationToken);

        await channel.ExchangeDeclareAsync(
            DeadLetterExchange, ExchangeType.Fanout, durable: true, autoDelete: false, cancellationToken: cancellationToken);

        await channel.QueueDeclareAsync(
            DeadLetterQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);

        await channel.QueueBindAsync(
            DeadLetterQueue, DeadLetterExchange, routingKey: string.Empty, cancellationToken: cancellationToken);
    }
}
