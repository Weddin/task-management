using FluentAssertions;
using TaskManagement.Core.Entities;
using TaskManagement.Eventing.Contracts;

namespace TaskManagement.UnitTests.Eventing;

/// <summary>
/// Tests for the mapping between the domain status enum and the status name carried by the
/// event contract on the broker.
/// </summary>
public class TaskStatusNamesTests
{
    [Theory]
    [InlineData(TaskItemStatus.New, "New")]
    [InlineData(TaskItemStatus.InProgress, "InProgress")]
    [InlineData(TaskItemStatus.Done, "Done")]
    public void Of_ReturnsTheEnumName(TaskItemStatus status, string expected)
    {
        TaskStatusNames.Of(status).Should().Be(expected);
    }

    [Theory]
    [InlineData("new", TaskItemStatus.New)]
    [InlineData("InProgress", TaskItemStatus.InProgress)]
    [InlineData("DONE", TaskItemStatus.Done)]
    public void Parse_MatchesNamesCaseInsensitively(string name, TaskItemStatus expected)
    {
        TaskStatusNames.Parse(name).Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("archived")]
    public void Parse_UnknownName_UsesTheFallback(string? name)
    {
        TaskStatusNames.Parse(name, TaskItemStatus.New).Should().Be(TaskItemStatus.New);
    }
}
