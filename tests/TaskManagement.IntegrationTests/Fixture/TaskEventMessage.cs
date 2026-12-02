using System.Text.Json;

namespace TaskManagement.IntegrationTests.Fixture;

/// <summary>
/// One raw message read from the task event queue, kept as a parsed JSON document.
/// Property names are looked up case-insensitively and one level into nested objects, so a message
/// produced by MassTransit and a message produced by a plain JSON producer are read the same way.
/// </summary>
public sealed class TaskEventMessage
{
    private const int MaxSearchDepth = 6;

    private readonly JsonDocument _document;

    private TaskEventMessage(string body, JsonDocument document)
    {
        Body = body;
        _document = document;
    }

    /// <summary>The message body exactly as it arrived on the queue.</summary>
    public string Body { get; }

    /// <summary>
    /// Parses a message body.
    /// </summary>
    /// <param name="body">UTF-8 body of the message.</param>
    /// <returns>The parsed message.</returns>
    public static TaskEventMessage Parse(string body) => new(body, JsonDocument.Parse(body));

    /// <summary>
    /// Reads a string property of the event.
    /// </summary>
    /// <param name="propertyName">Property name, matched case-insensitively.</param>
    /// <returns>The value, or <see langword="null"/> when the property is absent or not a string.</returns>
    public string? ReadString(string propertyName)
        => TryFind(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>
    /// Reports whether the event carries a meaningful value of the property.
    /// </summary>
    /// <param name="propertyName">Property name, matched case-insensitively.</param>
    /// <returns>
    /// <see langword="true"/> when the property exists and is neither <c>null</c> nor an empty string.
    /// A number counts as a value, so a producer that sends the numeric form of a status cannot pass as
    /// "no value".
    /// </returns>
    public bool HasValue(string propertyName)
        => TryFind(propertyName, out var value)
        && value.ValueKind != JsonValueKind.Null
        && !(value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString()));

    /// <summary>
    /// Reads a GUID property of the event.
    /// </summary>
    /// <param name="propertyName">Property name, matched case-insensitively.</param>
    /// <returns>The value, or <see langword="null"/> when the property is absent or not a GUID.</returns>
    public Guid? ReadGuid(string propertyName)
    {
        if (!TryFind(propertyName, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return Guid.TryParse(value.GetString(), out var parsed) ? parsed : null;
    }

    /// <inheritdoc />
    public override string ToString() => Body;

    private bool TryFind(string propertyName, out JsonElement value)
        => TryFindInObject(_document.RootElement, propertyName, 0, out value);

    private static bool TryFindInObject(JsonElement element, string propertyName, int depth, out JsonElement value)
    {
        value = default;

        if (depth > MaxSearchDepth || element.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        foreach (var property in element.EnumerateObject())
        {
            if (property.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;

                return true;
            }
        }

        foreach (var property in element.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Object
                && TryFindInObject(property.Value, propertyName, depth + 1, out value))
            {
                return true;
            }
        }

        return false;
    }
}
