using Microsoft.AspNetCore.Http;
using TaskManagement.Core.Exceptions;

namespace TaskManagement.Api.Middleware;

/// <summary>
/// Translates application and infrastructure exceptions into RFC 7231 problem responses,
/// keeping exception handling out of the endpoints.
/// </summary>
public sealed class TaskProblemDetailsHandler
{
    /// <summary>
    /// Maps an exception to an HTTP status code and a problem detail.
    /// </summary>
    /// <param name="exception">Exception thrown while processing the request.</param>
    /// <param name="statusCode">Resulting HTTP status code.</param>
    /// <param name="title">Short problem title.</param>
    /// <param name="detail">Human readable detail.</param>
    /// <returns><see langword="true"/> when the exception is known to this handler.</returns>
    public bool TryGetProblem(Exception exception, out int statusCode, out string title, out string detail)
    {
        switch (exception)
        {
            case TaskNotFoundException notFound:
                statusCode = StatusCodes.Status404NotFound;
                title = "Task not found";
                detail = $"Task {notFound.TaskId} does not exist.";
                return true;

            case TaskValidationException validation:
                statusCode = StatusCodes.Status400BadRequest;
                title = "Task validation failed";
                detail = string.Join(" ", validation.Errors);
                return true;

            case TaskConcurrencyException concurrency:
                statusCode = StatusCodes.Status409Conflict;
                title = "Task was changed concurrently";
                detail = $"Task {concurrency.TaskId} was modified by another request. Reload it and retry.";
                return true;

            case TaskEventPublicationException publication:
                statusCode = StatusCodes.Status502BadGateway;
                title = "Task event publication failed";
                detail = $"The task change was stored, but its event could not be published ({publication.Subject}).";
                return true;

            // A malformed body or an unknown enum value never reaches the application layer,
            // so it is reported here as a client error instead of an unhandled 500.
            case BadHttpRequestException badRequest:
                statusCode = StatusCodes.Status400BadRequest;
                title = "Request body is not valid";
                detail = badRequest.Message;
                return true;

            case System.Text.Json.JsonException json:
                statusCode = StatusCodes.Status400BadRequest;
                title = "Request body is not valid";
                detail = json.Message;
                return true;

            default:
                statusCode = StatusCodes.Status500InternalServerError;
                title = "Unexpected error";
                detail = "An unexpected error occurred while processing the request.";
                return false;
        }
    }
}
