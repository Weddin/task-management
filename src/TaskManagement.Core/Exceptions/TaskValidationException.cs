using FluentValidation;

namespace TaskManagement.Core.Exceptions;

/// <summary>
/// Task business rules were violated, for example an invalid status transition.
/// </summary>
public sealed class TaskValidationException : ApplicationErrorException
{
    /// <summary>
    /// Initializes the error with a list of violations.
    /// </summary>
    /// <param name="errors">Violation messages.</param>
    public TaskValidationException(IEnumerable<string> errors)
        : base(string.Join(" | ", errors))
    {
        Errors = errors.ToArray();
    }

    /// <summary>
    /// Initializes the error from a FluentValidation exception. A rule raised without a property
    /// context (an invalid status transition, for example) only carries a message, so the message
    /// is kept as the single error instead of producing an empty list.
    /// </summary>
    /// <param name="validationException">FluentValidation exception.</param>
    public TaskValidationException(ValidationException validationException)
        : this(Describe(validationException))
    {
    }

    private static IEnumerable<string> Describe(ValidationException validationException)
    {
        var messages = validationException.Errors
            .Select(error => error.ErrorMessage)
            .Where(message => !string.IsNullOrWhiteSpace(message))
            .ToArray();

        return messages.Length > 0
            ? messages
            : new[] { validationException.Message };
    }

    /// <summary>Violation messages.</summary>
    public IReadOnlyList<string> Errors { get; }
}
