namespace TaskManagement.Eventing.Configuration;

/// <summary>
/// The transports a task event can leave the API over. They are plain strings because the value comes
/// from configuration, where an unknown value has to be reported as a configuration problem instead of
/// failing inside an enum conversion.
/// </summary>
public static class TaskEventTransports
{
    /// <summary>Publish to the RabbitMQ event queue only: the asynchronous path of the specification.</summary>
    public const string QueueName = "Queue";

    /// <summary>Notify the listener service over HTTP only: the synchronous path of the specification.</summary>
    public const string HttpName = "Http";

    /// <summary>Send the event over both transports.</summary>
    public const string BothName = "Both";

    /// <summary>Names accepted in configuration, used to build error messages.</summary>
    public static IReadOnlyList<string> Names { get; } = [QueueName, HttpName, BothName];

    /// <summary>
    /// Reports whether a configured value names one of the supported transports.
    /// </summary>
    /// <param name="value">Value read from configuration.</param>
    /// <returns><see langword="true"/> when the value names a transport.</returns>
    public static bool IsKnown(string? value)
        => value is not null
           && (string.Equals(value, QueueName, StringComparison.OrdinalIgnoreCase)
               || string.Equals(value, HttpName, StringComparison.OrdinalIgnoreCase)
               || string.Equals(value, BothName, StringComparison.OrdinalIgnoreCase));
}
