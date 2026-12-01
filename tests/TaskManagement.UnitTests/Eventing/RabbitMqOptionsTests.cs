using FluentAssertions;
using TaskManagement.Eventing.Configuration;

namespace TaskManagement.UnitTests.Eventing;

/// <summary>
/// Tests for the startup validation of the RabbitMQ options: invalid values must be reported
/// with a clear message instead of failing later as a connection or declaration error.
/// </summary>
public class RabbitMqOptionsTests
{
    [Fact]
    public void Validate_DefaultOptions_AreUsable()
    {
        var options = new RabbitMqOptions();

        options.Validate().Should().BeEmpty();
    }

    [Fact]
    public void Validate_MissingHost_IsReported()
    {
        var options = new RabbitMqOptions { Host = string.Empty };

        options.Validate().Should().ContainSingle()
            .Which.Should().Contain("Host");
    }

    [Fact]
    public void Validate_MissingUsername_IsReported()
    {
        var options = new RabbitMqOptions { Username = " " };

        options.Validate().Should().ContainSingle()
            .Which.Should().Contain("Username");
    }

    [Fact]
    public void Validate_MissingEventQueue_IsReported()
    {
        var options = new RabbitMqOptions { EventQueue = string.Empty };

        options.Validate().Should().ContainSingle()
            .Which.Should().Contain("EventQueue");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(65536)]
    public void Validate_PortOutOfRange_IsReported(int port)
    {
        var options = new RabbitMqOptions { Port = port };

        options.Validate().Should().ContainSingle()
            .Which.Should().Contain("Port");
    }

    [Fact]
    public void Validate_VirtualHostWithoutSlash_IsReported()
    {
        var options = new RabbitMqOptions { VirtualHost = "taskmanagement" };

        options.Validate().Should().ContainSingle()
            .Which.Should().Contain("VirtualHost");
    }
}
