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

    [Theory]
    [InlineData("New", "InProgress", "New->InProgress")]
    [InlineData("InProgress", "Done", "InProgress->Done")]
    public void DescribeChange_RendersAStatusChange(string? previous, string current, string expected)
    {
        TaskStatusNames.DescribeChange(previous, current).Should().Be(expected);
    }

    [Theory]
    [InlineData("New")]
    [InlineData("InProgress")]
    [InlineData("Done")]
    public void DescribeChange_WithoutAStatusChange_RendersTheStatusOnce(string status)
    {
        // An update that kept the status is not a transition: the domain forbids Done -> Done, so a
        // log line must not claim one.
        TaskStatusNames.DescribeChange(status, status).Should().Be(status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void DescribeChange_WithoutACurrentStatus_RendersTheUnknownPlaceholder(string? current)
    {
        TaskStatusNames.DescribeChange("New", current).Should().Be(TaskStatusNames.UnknownStatusName);
        TaskStatusNames.DescribeChange(null, current).Should().Be(TaskStatusNames.UnknownStatusName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void DescribeChange_WithoutAPreviousStatus_RendersOnlyTheCurrentStatus(string? previous)
    {
        TaskStatusNames.DescribeChange(previous, "New").Should().Be("New");
    }
}
