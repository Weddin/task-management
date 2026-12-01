using TaskManagement.Core.Entities;

namespace TaskManagement.Eventing.Contracts;

/// <summary>
/// Maps <c>TaskItemStatus</c> between the domain enum and the string the event contract carries on
/// the broker. Publishing writes the enum name and consuming reads it back, which keeps the JSON
/// independent of the numeric values of the enum.
/// </summary>
public static class TaskStatusNames
{
    /// <summary>
    /// Converts a domain status to the name used in the event contract.
    /// </summary>
    /// <param name="status">Domain status.</param>
    /// <returns>The status name, for example <c>"InProgress"</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a declared status.</exception>
    public static string Of(TaskItemStatus status)
    {
        if (!Enum.IsDefined(typeof(TaskItemStatus), status))
        {
            throw new ArgumentOutOfRangeException(nameof(status), status, "The value is not a declared task status.");
        }

        return status.ToString();
    }

    /// <summary>
    /// Converts a status name from the event contract back to the domain status.
    /// </summary>
    /// <param name="status">Status name, matched case-insensitively.</param>
    /// <param name="fallback">Value returned when the name is unknown.</param>
    /// <returns>The parsed status, or <paramref name="fallback"/>.</returns>
    public static TaskItemStatus Parse(string? status, TaskItemStatus fallback = TaskItemStatus.New) =>
        !string.IsNullOrWhiteSpace(status)
        && Enum.TryParse(status, ignoreCase: true, out TaskItemStatus parsed)
        && Enum.IsDefined(typeof(TaskItemStatus), parsed)
            ? parsed
            : fallback;
}
