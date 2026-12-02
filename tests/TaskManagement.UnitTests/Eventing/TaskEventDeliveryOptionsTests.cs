using FluentAssertions;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using TaskManagement.Core.Abstractions;
using TaskManagement.Eventing.Configuration;
using TaskManagement.Eventing.Publishers;

namespace TaskManagement.UnitTests.Eventing;

/// <summary>
/// Tests for how a task event leaves the API. Both transports are on unless the configuration says
/// otherwise, and a transport that is supposed to notify the listener refuses to start without the
/// address of that listener: events that silently go nowhere are worse than a process that does not start.
/// </summary>
public class TaskEventDeliveryOptionsTests
{
    private const string ListenerAddress = "http://localhost:8081";

    private static IConfiguration BuildConfiguration(
        string transport,
        string listenerBaseUrl = ListenerAddress,
        string timeoutSeconds = "2")
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"{TaskEventDeliveryOptions.SectionName}:Transport"] = transport,
                [$"{TaskEventDeliveryOptions.SectionName}:ListenerBaseUrl"] = listenerBaseUrl,
                [$"{TaskEventDeliveryOptions.SectionName}:ListenerTimeoutSeconds"] = timeoutSeconds
            })
            .Build();
    }

    [Fact]
    public void TaskEventDeliveryOptions_WithoutAConfigurationSection_UsesBothTransports()
    {
        var options = new TaskEventDeliveryOptions();

        options.Transport.Should().Be(TaskEventTransports.BothName);
        options.SendsToQueue().Should().BeTrue();
        options.NotifiesListener().Should().BeTrue();

        // A notification is a side effect of a change that is already stored: it must not hold the
        // request open for as long as the default HTTP timeout would.
        options.ListenerTimeoutSeconds.Should().Be(2);
    }

    [Theory]
    [InlineData(TaskEventTransports.QueueName, true, false)]
    [InlineData(TaskEventTransports.HttpName, false, true)]
    [InlineData(TaskEventTransports.BothName, true, true)]
    [InlineData("queue", true, false)]
    [InlineData("BOTH", true, true)]
    public void Transports_FollowTheConfiguredName(string transport, bool sendsToQueue, bool notifiesListener)
    {
        var options = new TaskEventDeliveryOptions { Transport = transport };

        options.SendsToQueue().Should().Be(sendsToQueue);
        options.NotifiesListener().Should().Be(notifiesListener);
    }

    [Fact]
    public void Validate_QueueTransport_NeedsNoListenerAddress()
    {
        var options = new TaskEventDeliveryOptions
        {
            Transport = TaskEventTransports.QueueName,
            ListenerBaseUrl = string.Empty
        };

        options.Validate().Should().BeEmpty();
    }

    [Theory]
    [InlineData(TaskEventTransports.HttpName)]
    [InlineData(TaskEventTransports.BothName)]
    public void Validate_TransportThatNotifiesTheListener_RequiresAnAddress(string transport)
    {
        var options = new TaskEventDeliveryOptions
        {
            Transport = transport,
            ListenerBaseUrl = string.Empty
        };

        options.Validate()
            .Should()
            .Contain(problem => problem.Contains(nameof(TaskEventDeliveryOptions.ListenerBaseUrl)));
    }

    [Fact]
    public void Validate_ListenerAddressOfAnotherScheme_IsRejected()
    {
        var options = new TaskEventDeliveryOptions
        {
            Transport = TaskEventTransports.HttpName,
            ListenerBaseUrl = "amqp://localhost:5672"
        };

        options.Validate()
            .Should()
            .Contain(problem => problem.Contains(nameof(TaskEventDeliveryOptions.ListenerBaseUrl)));
    }

    [Fact]
    public void Validate_RelativeListenerAddress_IsRejected()
    {
        var options = new TaskEventDeliveryOptions
        {
            Transport = TaskEventTransports.HttpName,
            ListenerBaseUrl = "/api/task-events"
        };

        options.Validate()
            .Should()
            .Contain(problem => problem.Contains(nameof(TaskEventDeliveryOptions.ListenerBaseUrl)));
    }

    [Fact]
    public void Validate_UnknownTransport_IsRejectedWithTheKnownNames()
    {
        var options = new TaskEventDeliveryOptions
        {
            Transport = "Kafka",
            ListenerBaseUrl = string.Empty
        };

        options.Validate()
            .Should()
            .Contain(problem => problem.Contains(nameof(TaskEventDeliveryOptions.Transport)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(61)]
    public void Validate_ListenerTimeoutOutsideItsRange_IsRejected(int listenerTimeoutSeconds)
    {
        var options = new TaskEventDeliveryOptions
        {
            Transport = TaskEventTransports.HttpName,
            ListenerBaseUrl = ListenerAddress,
            ListenerTimeoutSeconds = listenerTimeoutSeconds
        };

        options.Validate()
            .Should()
            .Contain(problem => problem.Contains(nameof(TaskEventDeliveryOptions.ListenerTimeoutSeconds)));
    }

    [Fact]
    public void AddTaskEventPublishing_TransportWithoutAListenerAddress_FailsAtStartup()
    {
        var services = new ServiceCollection();

        var act = () => services.AddTaskEventPublishing(
            BuildConfiguration(TaskEventTransports.BothName, listenerBaseUrl: string.Empty));

        act.Should().Throw<InvalidOperationException>()
            .WithMessage($"*{TaskEventDeliveryOptions.SectionName}*{nameof(TaskEventDeliveryOptions.ListenerBaseUrl)}*");
    }

    [Theory]
    [InlineData(TaskEventTransports.QueueName, false)]
    [InlineData(TaskEventTransports.HttpName, true)]
    [InlineData(TaskEventTransports.BothName, true)]
    public void AddTaskEventPublishing_RegistersTheListenerTransportOnlyWhenItIsConfigured(
        string transport,
        bool expectsListenerTransport)
    {
        var services = new ServiceCollection();

        services.AddTaskEventPublishing(BuildConfiguration(transport));

        services.Any(descriptor => descriptor.ImplementationType == typeof(HttpTaskEventPublisher))
            .Should().Be(expectsListenerTransport);
    }

    [Theory]
    [InlineData(TaskEventTransports.QueueName, true)]
    [InlineData(TaskEventTransports.HttpName, false)]
    [InlineData(TaskEventTransports.BothName, true)]
    public void AddTaskEventPublishing_RegistersTheQueueTransportOnlyWhenItIsConfigured(
        string transport,
        bool expectsQueueTransport)
    {
        var services = new ServiceCollection();

        services.AddTaskEventPublishing(BuildConfiguration(transport));

        services.Any(descriptor => descriptor.ImplementationType == typeof(MassTransitTaskEventPublisher))
            .Should().Be(expectsQueueTransport);
    }

    [Fact]
    public void AddTaskEventPublishing_BothTransports_ResolvesOnePublisherThatCarriesBothTransports()
    {
        var services = new ServiceCollection();

        services.AddTaskEventPublishing(BuildConfiguration(TaskEventTransports.BothName));

        // The queue transport publishes through a MassTransit endpoint, and a double of it is enough to ask
        // the container what the API really resolves for ITaskEventPublisher.
        services.AddSingleton(new Mock<IPublishEndpoint>().Object);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<ITaskEventPublisher>()
            .Should().BeOfType<CompositeTaskEventPublisher>();
    }
}
