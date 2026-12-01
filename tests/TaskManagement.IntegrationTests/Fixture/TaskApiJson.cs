using System.Text.Json;
using System.Text.Json.Serialization;

namespace TaskManagement.IntegrationTests.Fixture;

/// <summary>
/// JSON options that mirror the HTTP contract of the task API: camelCase property names and task
/// statuses carried as camelCase names (<c>new</c>, <c>inProgress</c>, <c>done</c>) instead of the
/// numeric values of the enum.
/// </summary>
public static class TaskApiJson
{
    /// <summary>Options used for every request body and response body of the tests.</summary>
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };
}
