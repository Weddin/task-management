using FluentValidation;
using TaskManagement.Core.DTOs;
using TaskManagement.Core.Entities;

namespace TaskManagement.Core.Validation;

/// <summary>
/// Validation rules for <see cref="CreateTaskRequest"/>. HTTP input is validated before it can
/// reach the domain, so malformed requests never become domain exceptions.
/// </summary>
public class CreateTaskRequestValidator : AbstractValidator<CreateTaskRequest>
{
    /// <summary>
    /// Initializes the validation rules.
    /// </summary>
    public CreateTaskRequestValidator()
    {
        RuleFor(request => request.UserId)
            .NotEqual(Guid.Empty).WithMessage("userId is required.");

        RuleFor(request => request.Title)
            .NotEmpty().WithMessage("title is required.")
            .MaximumLength(TaskItem.MaxTitleLength)
            .WithMessage($"title must not exceed {TaskItem.MaxTitleLength} characters.");

        RuleFor(request => request.Description)
            .NotNull().WithMessage("description is required.")
            .MaximumLength(TaskItem.MaxDescriptionLength)
            .WithMessage($"description must not exceed {TaskItem.MaxDescriptionLength} characters.");

        RuleFor(request => request.Status)
            .Cascade(CascadeMode.Stop)
            .IsInEnum().WithMessage("status must be one of New, InProgress, Done.")
            .NotEqual(TaskItemStatus.Done)
            .WithMessage("a new task cannot start as Done: create it as New or InProgress, then move it to Done.");
    }
}
