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

    /// <summary>Status text rendered when the event carries no status at all.</summary>
    public const string UnknownStatusName = "unknown";

    /// <summary>
    /// Renders the status part of an event for a log line: <c>"New-&gt;InProgress"</c> when the task moved
    /// from one status to another, and a single status when it did not move. A single status is rendered
    /// when there is no previous one (a created or a deleted task) and when the previous status equals
    /// the current one (an update that kept the status), so a log line never claims a transition the
    /// domain forbids, such as <c>Done-&gt;Done</c>.
    /// </summary>
    /// <param name="previousStatus">Status before the change, <see langword="null"/> when there is none.</param>
    /// <param name="status">Status after the change, <see langword="null"/> when the event carries none.</param>
    /// <returns>The status change rendered as text.</returns>
    public static string DescribeChange(string? previousStatus, string? status)
    {
        // Without the status the event reached there is nothing to render an arrow to: describing a
        // change to an unknown status would invent the very transition this method exists to avoid.
        if (string.IsNullOrWhiteSpace(status))
        {
            return UnknownStatusName;
        }

        return string.IsNullOrWhiteSpace(previousStatus) || previousStatus == status
            ? status
            : $"{previousStatus}->{status}";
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
