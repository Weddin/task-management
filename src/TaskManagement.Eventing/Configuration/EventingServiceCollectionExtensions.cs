using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TaskManagement.Core.Abstractions;
using TaskManagement.Eventing.Consumers;
using TaskManagement.Eventing.Contracts;
using TaskManagement.Eventing.Publishers;

namespace TaskManagement.Eventing.Configuration;

/// <summary>
/// Composition-root helpers that wire MassTransit, so neither the API nor the worker
/// repeats bus configuration (Open/Closed: add a broker by adding an extension here).
/// </summary>
public static class EventingServiceCollectionExtensions
{
    /// <summary>
    /// Registers MassTransit with RabbitMQ and binds the options section.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <param name="consumeTaskEvents">
    /// When <see langword="true"/> the process also consumes task events on the durable
    /// event queue. Producers (the API) leave it disabled so every event is delivered to the
    /// dedicated listener instead of being split between processes.
    /// </param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="InvalidOperationException">
    /// The RabbitMQ section is missing or contains invalid values. Misconfiguration fails at
    /// startup instead of producing an unexplained connection or declaration failure later.
    /// </exception>
    public static IServiceCollection AddTaskEventing(
        this IServiceCollection services,
        IConfiguration configuration,
        bool consumeTaskEvents = false)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var options = configuration.GetSection(RabbitMqOptions.SectionName).Get<RabbitMqOptions>()
            ?? throw new InvalidOperationException(
                $"Configuration section '{RabbitMqOptions.SectionName}' is missing; " +
                "Host, Username and EventQueue are required.");

        var problems = options.Validate();

        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                $"Invalid {RabbitMqOptions.SectionName} configuration: {string.Join(" ", problems)}");
        }

        // An empty password is a configuration mistake rather than a credential. Failing here avoids
        // every RabbitMQ operation failing later with an authentication error after its retries.
        if (string.IsNullOrEmpty(options.Password))
        {
            throw new InvalidOperationException(
                $"Invalid {RabbitMqOptions.SectionName} configuration: " +
                $"{RabbitMqOptions.SectionName}:{nameof(RabbitMqOptions.Password)} is not configured; " +
                "set the RabbitMq__Password environment variable or store it with dotnet user-secrets.");
        }

        var topology = EventTopology.From(options);

        services.AddSingleton(options);
        services.AddSingleton(topology);

        // The producer declares the exchange, the queue and the binding itself, before the bus
        // starts: events published while no listener has ever run must still be routable.
        services.AddHostedService<EventTopologyInitializer>();

        services.AddMassTransit(bus =>
        {
            if (consumeTaskEvents)
            {
                bus.AddConsumer<TaskChangedEventConsumer>();
            }

            bus.UsingRabbitMq((context, cfg) =>
            {
                cfg.Host(new Uri($"amqp://{options.Host}:{options.Port}{options.VirtualHost}"), host =>
                {
                    host.Username(options.Username);
                    host.Password(options.Password);
                });

                cfg.UseMessageRetry(retry => retry.Interval(5, TimeSpan.FromSeconds(2)));

                // Publish topology of the producer: the message exchange is the event exchange
                // itself, and BindQueue declares exchange + queue + binding on the API side,
                // independently of the listener. The queue arguments match the listener and the
                // initializer, so no side conflicts with another side's declaration (406).
                cfg.Message<TaskChangedEvent>(message => message.SetEntityName(topology.Exchange));

                cfg.Publish<TaskChangedEvent>(publish =>
                    publish.BindQueue(topology.Exchange, topology.Queue, queue => topology.ConfigureQueue(queue)));

                cfg.DeployPublishTopology = true;

                if (consumeTaskEvents)
                {
                    cfg.ReceiveEndpoint(topology.Queue, endpoint =>
                    {
                        topology.ConfigureQueue(endpoint);

                        endpoint.ConfigureConsumers(context);
                    });
                }
            });
        });

        return services;
    }

    /// <summary>
    /// Registers the transport, or the transports, that carry task events out of the producing process:
    /// the synchronous notification of the listener service, the event queue, or both.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <returns>The same service collection.</returns>
    /// <remarks>
    /// Call it after <see cref="AddTaskEventing"/>: the queue transport needs the MassTransit publish
    /// endpoint that call registers.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The transport name is unknown, or the configuration asks for the synchronous notification without
    /// a usable listener address. Misconfiguration fails at startup instead of sending events to an
    /// address nobody listens on.
    /// </exception>
    public static IServiceCollection AddTaskEventPublishing(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var options = configuration.GetSection(TaskEventDeliveryOptions.SectionName).Get<TaskEventDeliveryOptions>()
            ?? new TaskEventDeliveryOptions();

        var problems = options.Validate();

        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                $"Invalid {TaskEventDeliveryOptions.SectionName} configuration: {string.Join(" ", problems)}");
        }

        services.AddSingleton(options);

        if (options.NotifiesListener())
        {
            services.AddHttpClient(HttpTaskEventPublisher.ClientName, client =>
            {
                client.BaseAddress = new Uri(options.ListenerBaseUrl);
                client.Timeout = TimeSpan.FromSeconds(options.ListenerTimeoutSeconds);
            });

            services.AddScoped<HttpTaskEventPublisher>();
        }

        if (options.SendsToQueue())
        {
            services.AddScoped<MassTransitTaskEventPublisher>();
        }

        if (options.SendsToQueue() && options.NotifiesListener())
        {
            // Both transports implement the same transport interface, so the composition spells out which
            // one plays which role instead of leaving it to overload resolution.
            services.AddScoped<ITaskEventPublisher>(provider => new CompositeTaskEventPublisher(
                provider.GetRequiredService<HttpTaskEventPublisher>(),
                provider.GetRequiredService<MassTransitTaskEventPublisher>()));
        }
        else if (options.NotifiesListener())
        {
            services.AddScoped<ITaskEventPublisher>(
                provider => provider.GetRequiredService<HttpTaskEventPublisher>());
        }
        else
        {
            services.AddScoped<ITaskEventPublisher>(
                provider => provider.GetRequiredService<MassTransitTaskEventPublisher>());
        }

        return services;
    }
}
