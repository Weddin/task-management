using System.Text;
using System.Text.Json;
using FluentAssertions;
using TaskManagement.Eventing.Contracts;

namespace TaskManagement.UnitTests.Eventing;

/// <summary>
/// Tests for the raw payload parser: it must accept the MassTransit transport envelope with the
/// numeric status that MassTransit produces, a plain JSON body with status names, any property
/// casing, and it must reject bodies that are not task events so they can be dead-lettered.
/// </summary>
public class TaskChangedEventPayloadParserTests
{
    private const string EnvelopeJson = """
        {
          "messageId": "01000000-ac15-0242-8eb7-08df4f9a2708",
          "correlationId": "f24292b4-e5ec-4eb6-8f30-79075c8404a1",
          "messageType": ["urn:message:TaskManagement.Eventing.Contracts:TaskChangedEvent"],
          "message": {
            "eventId": "f24292b4-e5ec-4eb6-8f30-79075c8404a1",
            "changeType": "task.created",
            "taskId": "33e7e06c-62f5-4192-8c22-6441a16a9e18",
            "userId": "11111111-1111-1111-1111-111111111111",
            "title": "raw json probe",
            "description": "capture actual payload",
            "status": 1,
            "previousStatus": 0,
            "createdAt": "2026-12-01T10:59:20.813375Z",
            "updatedAt": "2026-12-01T10:59:20.813375Z",
            "occurredAt": "2026-12-01T10:59:20.900000Z"
          }
        }
        """;

    [Fact]
    public void Parse_MassTransitEnvelopeWithNumericStatus_IsDecodedAndNormalized()
    {
        var payload = TaskChangedEventPayloadParser.Parse(Encoding.UTF8.GetBytes(EnvelopeJson));

        payload.Should().NotBeNull();
        payload!.ChangeType.Should().Be("task.created");
        payload.TaskId.Should().Be(Guid.Parse("33e7e06c-62f5-4192-8c22-6441a16a9e18"));
        payload.Status.Should().Be("InProgress");
        payload.PreviousStatus.Should().Be("New");
        payload.Title.Should().Be("raw json probe");
    }

    [Fact]
    public void Parse_PlainBodyWithStringStatus_IsDecoded()
    {
        var json = """
            {"eventId":"f24292b4-e5ec-4eb6-8f30-79075c8404a1","changeType":"task.updated",
             "taskId":"33e7e06c-62f5-4192-8c22-6441a16a9e18","userId":"11111111-1111-1111-1111-111111111111",
             "title":"plain","description":"","status":"Done","previousStatus":"inProgress",
             "createdAt":"2026-12-01T10:00:00Z","updatedAt":"2026-12-01T11:00:00Z","occurredAt":"2026-12-01T11:00:01Z"}
            """;

        var payload = TaskChangedEventPayloadParser.Parse(json);

        payload.Should().NotBeNull();
        payload!.Status.Should().Be("Done");
        payload.PreviousStatus.Should().Be("InProgress");
    }

    [Fact]
    public void Parse_EventWithANullPreviousStatus_IsDecodedWithoutOne()
    {
        var json = """
            {"changeType":"task.created","taskId":"33e7e06c-62f5-4192-8c22-6441a16a9e18",
             "status":"New","previousStatus":null}
            """;

        var payload = TaskChangedEventPayloadParser.Parse(json);

        payload.Should().NotBeNull();
        payload!.Status.Should().Be("New");
        payload.PreviousStatus.Should().BeNull("a created task has no previous status");
    }

    [Fact]
    public void Parse_EventWithoutAnyPreviousStatusProperty_IsDecodedWithoutOne()
    {
        var json = """
            {"changeType":"task.deleted","taskId":"33e7e06c-62f5-4192-8c22-6441a16a9e18","status":"Done"}
            """;

        var payload = TaskChangedEventPayloadParser.Parse(json);

        payload.Should().NotBeNull();
        payload!.ChangeType.Should().Be("task.deleted");
        payload.PreviousStatus.Should().BeNull("deleting a task is not a status change");
    }

    [Fact]
    public void Parse_EventWithANullStatus_IsDecodedWithoutOne()
    {
        var json = """
            {"changeType":"task.updated","taskId":"33e7e06c-62f5-4192-8c22-6441a16a9e18",
             "status":null,"previousStatus":"New"}
            """;

        var payload = TaskChangedEventPayloadParser.Parse(json);

        payload.Should().NotBeNull();
        payload!.Status.Should().BeNull(
            "System.Text.Json handles null itself, so the status converter is not asked to guess a status");

        // The log line must say that the status is unknown instead of rendering "New->".
        TaskStatusNames.DescribeChange(payload.PreviousStatus, payload.Status)
            .Should().Be(TaskStatusNames.UnknownStatusName);
    }

    [Fact]
    public void Parse_PascalCasePropertyNames_AreMatchedCaseInsensitively()
    {
        var json = """
            {"EventId":"f24292b4-e5ec-4eb6-8f30-79075c8404a1","ChangeType":"task.deleted",
             "TaskId":"33e7e06c-62f5-4192-8c22-6441a16a9e18","UserId":"11111111-1111-1111-1111-111111111111",
             "Title":"pascal","Description":"","Status":2,"PreviousStatus":2,
             "CreatedAt":"2026-12-01T10:00:00Z","UpdatedAt":"2026-12-01T11:00:00Z","OccurredAt":"2026-12-01T11:00:01Z"}
            """;

        var payload = TaskChangedEventPayloadParser.Parse(json);

        payload.Should().NotBeNull();
        payload!.ChangeType.Should().Be("task.deleted");
        payload.Status.Should().Be("Done");
    }

    [Fact]
    public void Parse_UnknownStatusNumber_IsRejected()
    {
        var json = """
            {"changeType":"task.created","taskId":"33e7e06c-62f5-4192-8c22-6441a16a9e18","status":99}
            """;

        var act = () => TaskChangedEventPayloadParser.Parse(json);

        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void Parse_UnknownStatusName_IsRejected()
    {
        var json = """
            {"changeType":"task.created","taskId":"33e7e06c-62f5-4192-8c22-6441a16a9e18","status":"archived"}
            """;

        var act = () => TaskChangedEventPayloadParser.Parse(json);

        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void Parse_NotAnObject_IsRejected()
    {
        var act = () => TaskChangedEventPayloadParser.Parse("[1,2,3]");

        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void Parse_InvalidJson_IsRejected()
    {
        var act = () => TaskChangedEventPayloadParser.Parse("{not json");

        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void Parse_EmptyBody_ReturnsNull()
    {
        TaskChangedEventPayloadParser.Parse(ReadOnlySpan<byte>.Empty).Should().BeNull();
    }
}
