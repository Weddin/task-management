using System.Text.Json;
using System.Text.Json.Serialization;
using TaskManagement.Core.Entities;

namespace TaskManagement.Eventing.Contracts;

/// <summary>
/// Reads a task status from JSON in the two forms that appear on the broker: the status name
/// (<c>"InProgress"</c>), which is what <see cref="TaskChangedEvent"/> publishes, and the numeric
/// value of <c>TaskItemStatus</c> (<c>1</c>), which older producers and third-party producers may
/// send. Both forms are normalized to the status name, so the rest of the listener only ever sees
/// one representation.
/// </summary>
/// <remarks>
/// This converter is for a reference type, so <see cref="P:System.Text.Json.Serialization.JsonConverter.HandleNull"/> is <see
/// langword="false"/> and System.Text.Json handles a JSON <c>null</c> itself: on a nullable property
/// a <c>null</c> arrives as <see langword="null"/> without calling <see cref="Read"/>. An absent
/// property keeps the property initializer. A consumer therefore treats "no status" as <see
/// langword="null"/> or an empty name, and <see cref="TaskStatusNames.DescribeChange"/> renders it as
/// <see cref="TaskStatusNames.UnknownStatusName"/>.
/// </remarks>
public sealed class TaskStatusJsonConverter : JsonConverter<string>
{
    /// <inheritdoc />
    /// <remarks>
    /// The <see cref="JsonTokenType.Null"/> case is defensive: it is not reached for a nullable
    /// property because of <see cref="P:System.Text.Json.Serialization.JsonConverter.HandleNull"/>, but it keeps the converter safe for
    /// direct use.
    /// </remarks>
    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Null:
                return string.Empty;

            case JsonTokenType.String:
                var name = reader.GetString();

                if (string.IsNullOrWhiteSpace(name))
                {
                    return string.Empty;
                }

                if (Enum.TryParse(name, ignoreCase: true, out TaskItemStatus parsed)
                    && Enum.IsDefined(typeof(TaskItemStatus), parsed))
                {
                    return parsed.ToString();
                }

                throw new JsonException($"'{name}' is not a known task status.");

            case JsonTokenType.Number:
                if (reader.TryGetInt32(out var number) && Enum.IsDefined(typeof(TaskItemStatus), number))
                {
                    return ((TaskItemStatus)number).ToString();
                }

                throw new JsonException("The status number does not match any known task status.");

            default:
                throw new JsonException("A task status must be a status name or a status number.");
        }
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}
