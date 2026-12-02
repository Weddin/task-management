using System.ComponentModel.DataAnnotations;

namespace TaskManagement.Eventing.Configuration;

/// <summary>
/// RabbitMQ connection and topology options shared by the API producer and the listener worker.
/// Both sides derive the exchange, queue and dead-letter names from these options, so a name
/// configured on one side is the same name on the other side.
/// </summary>
public sealed class RabbitMqOptions
{
    /// <summary>Name of the configuration section, see appsettings.json.</summary>
    public const string SectionName = "RabbitMq";

    /// <summary>RabbitMQ host name. Required.</summary>
    [Required]
    public string Host { get; init; } = "localhost";

    /// <summary>RabbitMQ port. Must be a valid TCP port.</summary>
    [Range(1, 65535)]
    public int Port { get; init; } = 5672;

    /// <summary>User name. Required.</summary>
    [Required]
    public string Username { get; init; } = "guest";

    /// <summary>
    /// Password of the user. It has no default on purpose: credentials come from the environment or
    /// user-secrets. Registering the eventing rejects an empty value with a clear message, so a missing
    /// password is a startup problem rather than a silent attempt to connect with a well-known
    /// development credential.
    /// </summary>
    public string Password { get; init; } = string.Empty;

    /// <summary>Virtual host. Must start with '/'.</summary>
    [Required]
    public string VirtualHost { get; init; } = "/";

    /// <summary>
    /// Prefix applied to every topology name this project declares: the event exchange, the event
    /// queue, the dead-letter exchange and the dead-letter queue. An empty prefix (the default)
    /// keeps the plain names, so a deployment can namespace its topology, for example
    /// <c>"EndpointPrefix": "staging:"</c> produces <c>staging:task-events</c>.
    /// A name that already starts with the prefix is not prefixed twice.
    /// </summary>
    public string EndpointPrefix { get; init; } = string.Empty;

    /// <summary>Name of the durable fanout exchange task events are published to. Required.</summary>
    [Required]
    public string EventExchange { get; init; } = "task-events";

    /// <summary>Name of the durable queue that stores task change events. Required.</summary>
    [Required]
    public string EventQueue { get; init; } = "task-events";

    /// <summary>Name of the exchange that receives rejected (poison) messages. Required.</summary>
    [Required]
    public string DeadLetterExchange { get; init; } = "task-events-dlx";

    /// <summary>Name of the queue that keeps rejected (poison) messages. Required.</summary>
    [Required]
    public string DeadLetterQueue { get; init; } = "task-events-dlq";

    /// <summary>Number of unacknowledged messages the raw listener prefetches.</summary>
    [Range((int)ushort.MinValue, (int)ushort.MaxValue)]
    public int PrefetchCount { get; init; } = 10;

    /// <summary>
    /// Validates the options and returns the description of every problem found.
    /// </summary>
    /// <returns>Validation messages; empty when the options are usable.</returns>
    public IReadOnlyList<string> Validate()
    {
        var results = new List<ValidationResult>();

        Validator.TryValidateObject(this, new ValidationContext(this), results, validateAllProperties: true);

        if (string.IsNullOrWhiteSpace(VirtualHost) || !VirtualHost.StartsWith('/'))
        {
            results.Add(new ValidationResult(
                $"{SectionName}:{nameof(VirtualHost)} must be a virtual host that starts with '/'."));
        }

        return results
            .Select(result => result.ErrorMessage ?? "Invalid option value.")
            .ToList();
    }
}
