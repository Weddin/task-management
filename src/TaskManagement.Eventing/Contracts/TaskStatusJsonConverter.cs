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
public sealed class TaskStatusJsonConverter : JsonConverter<string>
{
    /// <inheritdoc />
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
