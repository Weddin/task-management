using FluentValidation;
using TaskManagement.Core.DTOs;
using TaskManagement.Core.Entities;

namespace TaskManagement.Core.Validation;

/// <summary>
/// Validation rules for <see cref="UpdateTaskRequest"/>.
/// </summary>
public class UpdateTaskRequestValidator : AbstractValidator<UpdateTaskRequest>
{
    /// <summary>
    /// Initializes the validation rules.
    /// </summary>
    public UpdateTaskRequestValidator()
    {
        RuleFor(request => request.Title)
            .NotEmpty().WithMessage("title is required.")
            .MaximumLength(TaskItem.MaxTitleLength)
            .WithMessage($"title must not exceed {TaskItem.MaxTitleLength} characters.");

        RuleFor(request => request.Description)
            .NotNull().WithMessage("description is required.")
            .MaximumLength(TaskItem.MaxDescriptionLength)
            .WithMessage($"description must not exceed {TaskItem.MaxDescriptionLength} characters.");

        RuleFor(request => request.Status)
            .IsInEnum().WithMessage("status must be one of New, InProgress, Done.");

        RuleFor(request => request.Version)
            .GreaterThanOrEqualTo(1).When(request => request.Version.HasValue)
            .WithMessage("version must be a positive number taken from a previous read of the task.");
    }
}
