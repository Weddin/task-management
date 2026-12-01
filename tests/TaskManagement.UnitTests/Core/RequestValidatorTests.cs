using FluentAssertions;
using TaskManagement.Core.DTOs;
using TaskManagement.Core.Validation;
using TaskManagement.Core.Entities;

namespace TaskManagement.UnitTests.Core;

/// <summary>
/// Tests for the request validators that guard the HTTP boundary.
/// </summary>
public class RequestValidatorTests
{
    private static readonly Guid OwnerId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public async Task CreateTaskRequestValidator_AcceptsAWellFormedRequest()
    {
        var request = new CreateTaskRequest(OwnerId, "Title", "Description", TaskItemStatus.New);

        var result = await new CreateTaskRequestValidator().ValidateAsync(request);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task CreateTaskRequestValidator_RejectsAnEmptyUserId()
    {
        var request = new CreateTaskRequest(Guid.Empty, "Title", "Description");

        var result = await new CreateTaskRequestValidator().ValidateAsync(request);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle(error => error.PropertyName == nameof(CreateTaskRequest.UserId));
    }

    [Fact]
    public async Task CreateTaskRequestValidator_RejectsAnOverlongTitleAndDescription()
    {
        var request = new CreateTaskRequest(
            OwnerId,
            new string('t', TaskItem.MaxTitleLength + 1),
            new string('d', TaskItem.MaxDescriptionLength + 1));

        var result = await new CreateTaskRequestValidator().ValidateAsync(request);

        result.IsValid.Should().BeFalse();
        result.Errors.Select(error => error.PropertyName)
            .Should().Contain(nameof(CreateTaskRequest.Title))
            .And.Contain(nameof(CreateTaskRequest.Description));
    }

    [Fact]
    public async Task CreateTaskRequestValidator_RejectsAStatusOutsideTheEnum()
    {
        var request = new CreateTaskRequest(OwnerId, "Title", "Description", (TaskItemStatus)99);

        var result = await new CreateTaskRequestValidator().ValidateAsync(request);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle(error => error.PropertyName == nameof(CreateTaskRequest.Status));
    }

    [Fact]
    public async Task UpdateTaskRequestValidator_RequiresTitleAndDescription()
    {
        var request = new UpdateTaskRequest(string.Empty, null!, TaskItemStatus.New);

        var result = await new UpdateTaskRequestValidator().ValidateAsync(request);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().HaveCount(2);
    }

    [Fact]
    public async Task CreateTaskRequestValidator_RejectsATaskThatIsCreatedAlreadyDone()
    {
        var request = new CreateTaskRequest(OwnerId, "Title", "Description", TaskItemStatus.Done);

        var result = await new CreateTaskRequestValidator().ValidateAsync(request);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle(error => error.PropertyName == nameof(CreateTaskRequest.Status));
    }

    [Fact]
    public async Task UpdateTaskRequestValidator_RejectsANonPositiveVersion()
    {
        var request = new UpdateTaskRequest("Title", "Description", TaskItemStatus.InProgress, Version: 0);

        var result = await new UpdateTaskRequestValidator().ValidateAsync(request);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle(error => error.PropertyName == nameof(UpdateTaskRequest.Version));
    }

    [Fact]
    public async Task UpdateTaskRequestValidator_AllowsOmittingTheVersion()
    {
        var request = new UpdateTaskRequest("Title", "Description", TaskItemStatus.InProgress);

        var result = await new UpdateTaskRequestValidator().ValidateAsync(request);

        result.IsValid.Should().BeTrue();
    }
}
