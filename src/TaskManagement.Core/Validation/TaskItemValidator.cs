using FluentValidation;
using TaskManagement.Core.Entities;

namespace TaskManagement.Core.Validation;

/// <summary>
/// Validation rules for the <see cref="TaskItem"/> domain entity.
/// </summary>
public class TaskItemValidator : AbstractValidator<TaskItem>
{
    /// <summary>
    /// Initializes the validation rules for a task.
    /// </summary>
    public TaskItemValidator()
    {
        RuleFor(task => task.Title)
            .NotEmpty().WithMessage("Task title is required.")
            .MaximumLength(TaskItem.MaxTitleLength)
            .WithMessage($"Task title must not exceed {TaskItem.MaxTitleLength} characters.");

        RuleFor(task => task.Description)
            .NotNull().WithMessage("Task description is required.")
            .MaximumLength(TaskItem.MaxDescriptionLength)
            .WithMessage($"Task description must not exceed {TaskItem.MaxDescriptionLength} characters.");

        RuleFor(task => task.UserId)
            .NotEqual(Guid.Empty).WithMessage("User identifier is required.");

        RuleFor(task => task.Status)
            .IsInEnum().WithMessage("Task status has an unsupported value.");
    }
}

/// <summary>
/// Validation rules for the content a pending update wants to apply, evaluated before the
/// aggregate is modified so a rejected update cannot leave the entity half changed.
/// </summary>
public class UpdateCandidateValidator : AbstractValidator<TaskItem.UpdateCandidate>
{
    /// <summary>
    /// Initializes the validation rules for candidate content.
    /// </summary>
    public UpdateCandidateValidator()
    {
        RuleFor(candidate => candidate.Title)
            .NotEmpty().WithMessage("Task title is required.")
            .MaximumLength(TaskItem.MaxTitleLength)
            .WithMessage($"Task title must not exceed {TaskItem.MaxTitleLength} characters.");

        RuleFor(candidate => candidate.Description)
            .NotNull().WithMessage("Task description is required.")
            .MaximumLength(TaskItem.MaxDescriptionLength)
            .WithMessage($"Task description must not exceed {TaskItem.MaxDescriptionLength} characters.");
    }
}
