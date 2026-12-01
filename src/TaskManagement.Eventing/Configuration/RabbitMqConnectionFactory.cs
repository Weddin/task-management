using RabbitMQ.Client;

namespace TaskManagement.Eventing.Configuration;

/// <summary>
/// Creates RabbitMQ connections for the plain-client parts of the eventing: the topology
/// initializer and the raw listener. MassTransit builds its own connections from the same options.
/// </summary>
public static class RabbitMqConnectionFactory
{
    /// <summary>
    /// Builds a connection factory from the configured options.
    /// </summary>
    /// <param name="options">RabbitMQ options.</param>
    /// <param name="clientProvidedName">Connection name shown in the RabbitMQ management UI.</param>
    /// <returns>A connection factory that reports connection failures instead of recovering silently.</returns>
    public static ConnectionFactory Create(RabbitMqOptions options, string? clientProvidedName = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        return new ConnectionFactory
        {
            HostName = options.Host,
            Port = options.Port,
            UserName = options.Username,
            Password = options.Password,
            VirtualHost = options.VirtualHost,
            ClientProvidedName = clientProvidedName,

            // The raw listener owns reconnection: it reconnects with its own backoff, so the
            // client must surface the shutdown instead of recovering in the background.
            AutomaticRecoveryEnabled = false
        };
    }
}
