using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TaskManagement.Eventing.Configuration;

namespace TaskManagement.UnitTests.Eventing;

/// <summary>
/// Tests for the composition root: invalid RabbitMQ configuration must fail fast with a clear
/// message, and valid configuration must register the shared topology so every side of the
/// eventing derives the same names.
/// </summary>
public class EventingServiceCollectionExtensionsTests
{
    private static IConfiguration BuildConfiguration(
        string host = "localhost",
        string username = "guest",
        string password = "guest",
        int port = 5672)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"{RabbitMqOptions.SectionName}:Host"] = host,
                [$"{RabbitMqOptions.SectionName}:Port"] = port.ToString(),
                [$"{RabbitMqOptions.SectionName}:Username"] = username,
                [$"{RabbitMqOptions.SectionName}:Password"] = password,
                [$"{RabbitMqOptions.SectionName}:VirtualHost"] = "/",
                [$"{RabbitMqOptions.SectionName}:EventQueue"] = "task-events"
            })
            .Build();
    }

    [Fact]
    public void AddTaskEventing_ValidConfiguration_RegistersOptionsAndTopology()
    {
        var services = new ServiceCollection();

        services.AddTaskEventing(BuildConfiguration());

        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<RabbitMqOptions>();
        var topology = provider.GetRequiredService<EventTopology>();

        topology.Queue.Should().Be(options.EventQueue);
        topology.Exchange.Should().Be(options.EventExchange);
    }

    [Fact]
    public void AddTaskEventing_MissingHost_FailsWithAClearMessage()
    {
        var services = new ServiceCollection();

        var act = () => services.AddTaskEventing(BuildConfiguration(host: string.Empty));

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*Host*");
    }

    [Fact]
    public void AddTaskEventing_InvalidPort_FailsWithAClearMessage()
    {
        var services = new ServiceCollection();

        var act = () => services.AddTaskEventing(BuildConfiguration(port: 0));

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*Port*");
    }

    [Fact]
    public void AddTaskEventing_MissingSection_FailsWithAClearMessage()
    {
        var services = new ServiceCollection();

        var act = () => services.AddTaskEventing(new ConfigurationBuilder().Build());

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*RabbitMq*");
    }

    [Fact]
    public void AddTaskEventing_MissingPassword_FailsWithAClearMessage()
    {
        var services = new ServiceCollection();

        var act = () => services.AddTaskEventing(BuildConfiguration(password: string.Empty));

        // Without this the process would start and every broker operation would fail with an
        // authentication error only after its retries.
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*Password*not configured*");
    }
}
