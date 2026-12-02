namespace TaskManagement.Eventing.Contracts;

/// <summary>
/// Rules that decide whether a received task event is worth recording. They are shared by every way the
/// listener receives an event, so the same malformed event is rejected the same way over the queue and
/// over HTTP instead of being logged as a task change with an empty identifier.
/// </summary>
public static class TaskEventRules
{
    /// <summary>
    /// Reports whether a change type is one this service produces.
    /// </summary>
    /// <param name="changeType">Change type read from the event.</param>
    /// <returns><see langword="true"/> for <see cref="TaskChangedEvent.CreatedType"/>, <see cref="TaskChangedEvent.UpdatedType"/> or <see cref="TaskChangedEvent.DeletedType"/>.</returns>
    public static bool IsKnownChangeType(string? changeType)
        => changeType is not null
           && (string.Equals(changeType, TaskChangedEvent.CreatedType, StringComparison.OrdinalIgnoreCase)
               || string.Equals(changeType, TaskChangedEvent.UpdatedType, StringComparison.OrdinalIgnoreCase)
               || string.Equals(changeType, TaskChangedEvent.DeletedType, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Reports whether an event carries the identifiers a recorded change has to have.
    /// </summary>
    /// <param name="payload">Event as it was received.</param>
    /// <param name="problem">Description of the first broken rule, when the event is rejected.</param>
    /// <returns><see langword="true"/> when the event can be recorded.</returns>
    public static bool IsRecordable(TaskChangedEventPayload payload, out string problem)
    {
        ArgumentNullException.ThrowIfNull(payload);

        if (!IsKnownChangeType(payload.ChangeType))
        {
            problem = $"'{nameof(payload.ChangeType)} must be one of " +
                $"'{TaskChangedEvent.CreatedType}', '{TaskChangedEvent.UpdatedType}', " +
                $"'{TaskChangedEvent.DeletedType}'.";

            return false;
        }

        if (payload.TaskId == Guid.Empty)
        {
            problem = $"'{nameof(payload.TaskId)} is required.";

            return false;
        }

        if (payload.UserId == Guid.Empty)
        {
            problem = $"'{nameof(payload.UserId)} is required.";

            return false;
        }

        if (string.IsNullOrWhiteSpace(payload.Title))
        {
            problem = $"'{nameof(payload.Title)} is required.";

            return false;
        }

        problem = string.Empty;

        return true;
    }
}
