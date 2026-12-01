using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using TaskManagement.Core.DTOs;
using TaskManagement.Core.Validation;

namespace TaskManagement.Api.Endpoints;

/// <summary>
/// Translates FluentValidation results into an RFC 7231 validation problem response.
/// </summary>
internal static class ValidationProblemFactory
{
    /// <summary>
    /// Builds a problem response for a failed validation result.
    /// </summary>
    /// <param name="result">Failed validation result.</param>
    /// <returns>A validation problem HTTP result.</returns>
    public static IResult From(FluentValidation.Results.ValidationResult result)
    {
        var errors = new Dictionary<string, List<string>>();

        foreach (var failure in result.Errors)
        {
            if (!errors.TryGetValue(failure.PropertyName, out var messages))
            {
                messages = [];
                errors[failure.PropertyName] = messages;
            }

            messages.Add(failure.ErrorMessage);
        }

        return Results.ValidationProblem(errors.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.ToArray()));
    }
}

/// <summary>
/// FluentValidation based request validation helpers used by the endpoints.
/// </summary>
internal static class RequestValidation
{
    /// <summary>
    /// Validates a task creation request.
    /// </summary>
    /// <param name="request">Request body.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A validation problem result when the request is invalid, otherwise <see langword="null"/>.</returns>
    public static async Task<IResult?> ValidateAsync(CreateTaskRequest request, CancellationToken cancellationToken)
    {
        var result = await new CreateTaskRequestValidator().ValidateAsync(request, cancellationToken);

        return result.IsValid ? null : ValidationProblemFactory.From(result);
    }

    /// <summary>
    /// Validates a task update request.
    /// </summary>
    /// <param name="request">Request body.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A validation problem result when the request is invalid, otherwise <see langword="null"/>.</returns>
    public static async Task<IResult?> ValidateAsync(UpdateTaskRequest request, CancellationToken cancellationToken)
    {
        var result = await new UpdateTaskRequestValidator().ValidateAsync(request, cancellationToken);

        return result.IsValid ? null : ValidationProblemFactory.From(result);
    }
}
