using System.Text.Json.Serialization;

namespace TaskManagement.Eventing.Contracts;

/// <summary>
/// Integration event published whenever a task is created, updated or deleted.
/// The event is published to the fanout exchange of the event topology, so its JSON shape is part
/// of the contract between the API and any consumer, including consumers that are not MassTransit
/// based. Statuses are therefore carried as the <see cref="TaskManagement.Core.Entities.TaskItemStatus"/>
/// name (for example <c>"InProgress"</c>) instead of the numeric value of the enum, which a plain
/// JSON consumer cannot interpret without knowing the enum declaration.
/// </summary>
public sealed record TaskChangedEvent
{
    /// <summary>Kind of the change that produced the event.</summary>
    public const string CreatedType = "task.created";

    /// <summary>Kind of the change for an update.</summary>
    public const string UpdatedType = "task.updated";

    /// <summary>Kind of the change for a deletion.</summary>
    public const string DeletedType = "task.deleted";

    /// <summary>Unique identifier of this event occurrence, used for idempotent logging.</summary>
    public Guid EventId { get; init; } = Guid.NewGuid();

    /// <summary>One of <see cref="CreatedType"/>, <see cref="UpdatedType"/>, <see cref="DeletedType"/>.</summary>
    public string ChangeType { get; init; } = CreatedType;

    /// <summary>Identifier of the task the event refers to.</summary>
    public Guid TaskId { get; init; }

    /// <summary>Identifier of the user who owns the task.</summary>
    public Guid UserId { get; init; }

    /// <summary>Task title at the moment of the change.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>Task description at the moment of the change.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>
    /// Task status after the change, as the name of <c>TaskItemStatus</c>: New, InProgress or Done.
    /// The converter also accepts the numeric form produced by older producers, so consumers keep
    /// working while such producers are being upgraded.
    /// </summary>
    [JsonConverter(typeof(TaskStatusJsonConverter))]
    public string Status { get; init; } = string.Empty;

    /// <summary>
    /// Task status before the change, as the name of <c>TaskItemStatus</c>, or <see langword="null"/>
    /// when the event is not a status change: a created task has no previous status, and a deleted
    /// task is reported with the status it had at the moment of deletion. For an update that kept the
    /// status, <see cref="PreviousStatus"/> equals <see cref="Status"/>.
    /// </summary>
    [JsonConverter(typeof(TaskStatusJsonConverter))]
    public string? PreviousStatus { get; init; }

    /// <summary>Creation timestamp of the task in UTC.</summary>
    public DateTime CreatedAt { get; init; }

    /// <summary>Modification timestamp of the task in UTC.</summary>
    public DateTime UpdatedAt { get; init; }

    /// <summary>Instant when the event was produced, in UTC.</summary>
    public DateTime OccurredAt { get; init; } = DateTime.UtcNow;

    /// <summary>
    /// Converts the event into the payload shape the listener records, so every transport logs the same
    /// fields through the same helper.
    /// </summary>
    /// <returns>Payload carrying the same values as this event.</returns>
    public TaskChangedEventPayload ToPayload() => new()
    {
        EventId = EventId,
        ChangeType = ChangeType,
        TaskId = TaskId,
        UserId = UserId,
        Title = Title,
        Description = Description,
        Status = Status,
        PreviousStatus = PreviousStatus,
        CreatedAt = CreatedAt,
        UpdatedAt = UpdatedAt,
        OccurredAt = OccurredAt
    };
}
