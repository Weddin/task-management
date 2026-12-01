using FluentAssertions;
using TaskManagement.Eventing.Configuration;

namespace TaskManagement.UnitTests.Eventing;

/// <summary>
/// Tests for the topology naming rules: every entity name must carry the configured endpoint
/// prefix exactly once, so the producer and the listener derive identical names.
/// </summary>
public class EventTopologyTests
{
    [Fact]
    public void From_WithoutPrefix_KeepsThePlainNames()
    {
        var options = new RabbitMqOptions();

        var topology = EventTopology.From(options);

        topology.Exchange.Should().Be("task-events");
        topology.Queue.Should().Be("task-events");
        topology.DeadLetterExchange.Should().Be("task-events-dlx");
        topology.DeadLetterQueue.Should().Be("task-events-dlq");
    }

    [Fact]
    public void From_WithPrefix_PrefixesEveryName()
    {
        var options = new RabbitMqOptions { EndpointPrefix = "staging:" };

        var topology = EventTopology.From(options);

        topology.Exchange.Should().Be("staging:task-events");
        topology.Queue.Should().Be("staging:task-events");
        topology.DeadLetterExchange.Should().Be("staging:task-events-dlx");
        topology.DeadLetterQueue.Should().Be("staging:task-events-dlq");
    }

    [Fact]
    public void ApplyPrefix_DoesNotPrefixANameTwice()
    {
        EventTopology.ApplyPrefix("staging:", "staging:task-events").Should().Be("staging:task-events");
    }

    [Fact]
    public void ApplyPrefix_WithEmptyPrefix_ReturnsTheNameUnchanged()
    {
        EventTopology.ApplyPrefix(null, "task-events").Should().Be("task-events");
        EventTopology.ApplyPrefix(string.Empty, "task-events").Should().Be("task-events");
    }

    [Fact]
    public void QueueArguments_DeclareTheDeadLetterExchangeOnTheEventQueue()
    {
        var topology = EventTopology.From(new RabbitMqOptions { EndpointPrefix = "qa:" });

        topology.QueueArguments.Should().Contain(
            EventTopology.DeadLetterExchangeArgument,
            "qa:task-events-dlx");
    }
}
