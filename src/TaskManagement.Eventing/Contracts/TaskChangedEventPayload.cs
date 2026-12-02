using System.Text.Json.Serialization;

namespace TaskManagement.Eventing.Contracts;

/// <summary>
/// JSON representation of <see cref="TaskChangedEvent"/> as it appears on the queue. Property names
/// are matched case-insensitively by <see cref="TaskChangedEventPayloadParser"/>, and statuses are
/// read both as names and as numbers, so the raw listener can decode messages produced by
/// MassTransit as well as messages produced by a plain JSON producer.
/// </summary>
public sealed record TaskChangedEventPayload
{
    /// <summary>Identifier of the event occurrence.</summary>
    [JsonPropertyName("eventId")]
    public Guid EventId { get; init; }

    /// <summary>Kind of the change.</summary>
    [JsonPropertyName("changeType")]
    public string ChangeType { get; init; } = string.Empty;

    /// <summary>Task identifier.</summary>
    [JsonPropertyName("taskId")]
    public Guid TaskId { get; init; }

    /// <summary>Owning user identifier.</summary>
    [JsonPropertyName("userId")]
    public Guid UserId { get; init; }

    /// <summary>Task title.</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    /// <summary>Task description.</summary>
    [JsonPropertyName("description")]
    public string Description { get; init; } = string.Empty;

    /// <summary>Status after the change, normalized to the status name.</summary>
    [JsonPropertyName("status")]
    [JsonConverter(typeof(TaskStatusJsonConverter))]
    public string Status { get; init; } = string.Empty;

    /// <summary>
    /// Status before the change, normalized to the status name, or <see langword="null"/> when the
    /// event carries none (create and delete).
    /// </summary>
    [JsonPropertyName("previousStatus")]
    [JsonConverter(typeof(TaskStatusJsonConverter))]
    public string? PreviousStatus { get; init; }

    /// <summary>Task creation timestamp in UTC.</summary>
    [JsonPropertyName("createdAt")]
    public DateTime CreatedAt { get; init; }

    /// <summary>Task modification timestamp in UTC.</summary>
    [JsonPropertyName("updatedAt")]
    public DateTime UpdatedAt { get; init; }

    /// <summary>Instant the event was produced, in UTC.</summary>
    [JsonPropertyName("occurredAt")]
    public DateTime OccurredAt { get; init; }
}
