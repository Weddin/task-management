using System.ComponentModel.DataAnnotations;

namespace TaskManagement.Eventing.Configuration;

/// <summary>
/// Decides how a task event leaves the API and how the listener service is notified of it. The queue
/// transport and the synchronous HTTP transport are independent, so a deployment can run the
/// asynchronous path, the synchronous path, or both without changing code.
/// </summary>
public sealed class TaskEventDeliveryOptions
{
    /// <summary>Name of the configuration section, see appsettings.json.</summary>
    public const string SectionName = "TaskEvents";

    /// <summary>
    /// Transport the event is sent over: <see cref="TaskEventTransports.QueueName"/>,
    /// <see cref="TaskEventTransports.HttpName"/> or <see cref="TaskEventTransports.BothName"/>.
    /// Both transports are used when the key is absent.
    /// </summary>
    public string Transport { get; init; } = TaskEventTransports.BothName;

    /// <summary>
    /// Base address of the listener service, for example <c>http://localhost:8081</c>. Required when the
    /// event notifies the listener over HTTP. It has no default on purpose: pointing the API at a
    /// guessed address produces events that silently go nowhere.
    /// </summary>
    public string ListenerBaseUrl { get; init; } = string.Empty;

    /// <summary>
    /// How long the API waits for the listener to accept the event. A notification is a side effect of a
    /// task change, so it must not hold the request open for as long as a default HTTP timeout would.
    /// </summary>
    [Range(1, 60)]
    public int ListenerTimeoutSeconds { get; init; } = 2;

    /// <summary>
    /// Reports whether the event is published to the RabbitMQ event queue.
    /// </summary>
    /// <returns><see langword="true"/> for <see cref="TaskEventTransports.QueueName"/> and <see cref="TaskEventTransports.BothName"/>.</returns>
    public bool SendsToQueue()
        => string.Equals(Transport, TaskEventTransports.QueueName, StringComparison.OrdinalIgnoreCase)
           || string.Equals(Transport, TaskEventTransports.BothName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reports whether the listener service is notified over HTTP.
    /// </summary>
    /// <returns><see langword="true"/> for <see cref="TaskEventTransports.HttpName"/> and <see cref="TaskEventTransports.BothName"/>.</returns>
    public bool NotifiesListener()
        => string.Equals(Transport, TaskEventTransports.HttpName, StringComparison.OrdinalIgnoreCase)
           || string.Equals(Transport, TaskEventTransports.BothName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Validates the options and returns the description of every problem found.
    /// </summary>
    /// <returns>Validation messages; empty when the options are usable.</returns>
    public IReadOnlyList<string> Validate()
    {
        var results = new List<ValidationResult>();

        Validator.TryValidateObject(this, new ValidationContext(this), results, validateAllProperties: true);

        if (!TaskEventTransports.IsKnown(Transport))
        {
            results.Add(new ValidationResult(
                $"{SectionName}:{nameof(Transport)} must be one of {string.Join(", ", TaskEventTransports.Names)}."));
        }

        if (NotifiesListener() && !IsHttpAddress(ListenerBaseUrl))
        {
            results.Add(new ValidationResult(
                $"{SectionName}:{nameof(ListenerBaseUrl)} must be an absolute http or https address " +
                $"of the task event listener when {nameof(Transport)} is " +
                $"{TaskEventTransports.HttpName} or {TaskEventTransports.BothName}."));
        }

        return results
            .Select(result => result.ErrorMessage ?? "Invalid option value.")
            .ToList();
    }

    private static bool IsHttpAddress(string value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri)
           && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
