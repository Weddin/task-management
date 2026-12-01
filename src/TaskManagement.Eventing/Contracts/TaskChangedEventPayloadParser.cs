using System.Text;
using System.Text.Json;

namespace TaskManagement.Eventing.Contracts;

/// <summary>
/// Decodes the JSON body of a task event message. MassTransit wraps the message body in a transport
/// envelope (<c>messageId</c>, <c>conversationId</c>, <c>message</c>, ...), while a plain producer
/// writes the body directly, so the parser accepts both shapes and ignores the casing of property
/// names.
/// </summary>
public static class TaskChangedEventPayloadParser
{
    /// <summary>Name of the envelope property that holds the message body.</summary>
    public const string EnvelopeBodyProperty = "message";

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    /// <summary>
    /// Parses a message body.
    /// </summary>
    /// <param name="json">Raw JSON body of the message.</param>
    /// <returns>The decoded event, or <see langword="null"/> when the body is empty.</returns>
    /// <exception cref="JsonException">The body is not a readable task event.</exception>
    public static TaskChangedEventPayload? Parse(ReadOnlySpan<byte> json)
    {
        if (json.IsEmpty)
        {
            return null;
        }

        using var document = JsonDocument.Parse(json.ToArray(), DocumentOptions);

        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("A task event body must be a JSON object.");
        }

        JsonElement body = root;

        foreach (var property in root.EnumerateObject())
        {
            if (property.NameEquals(EnvelopeBodyProperty)
                || string.Equals(property.Name, EnvelopeBodyProperty, StringComparison.OrdinalIgnoreCase))
            {
                if (property.Value.ValueKind == JsonValueKind.Object)
                {
                    body = property.Value;
                }

                break;
            }
        }

        return body.Deserialize<TaskChangedEventPayload>(SerializerOptions);
    }

    /// <summary>
    /// Parses a message body given as text.
    /// </summary>
    /// <param name="json">Raw JSON body of the message.</param>
    /// <returns>The decoded event, or <see langword="null"/> when the body is empty.</returns>
    /// <exception cref="JsonException">The body is not a readable task event.</exception>
    public static TaskChangedEventPayload? Parse(string json)
    {
        ArgumentException.ThrowIfNullOrEmpty(json);

        return Parse(Encoding.UTF8.GetBytes(json).AsSpan());
    }
}
