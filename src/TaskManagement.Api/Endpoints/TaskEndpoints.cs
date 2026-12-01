using Microsoft.AspNetCore.Http;
using TaskManagement.Core.DTOs;
using TaskManagement.Core.Exceptions;
using TaskManagement.Core.Services;
using TaskManagement.Core.Validation;

namespace TaskManagement.Api.Endpoints;

/// <summary>
/// HTTP endpoints of the task management API. Endpoints only translate between HTTP and the
/// application service; all business rules live in the domain and application layers.
/// </summary>
public static class TaskEndpoints
{
    /// <summary>
    /// Maps the CRUD endpoints for tasks.
    /// </summary>
    /// <param name="group">Endpoint group.</param>
    /// <returns>The same endpoint group.</returns>
    public static RouteGroupBuilder MapTaskEndpoints(this RouteGroupBuilder group)
    {
        group.MapPost("/", CreateAsync)
            .WithName("CreateTask")
            .WithSummary("Creates a task for a user. A new task starts its lifecycle, so it can be created as new or inProgress, but not as done.")
            .Produces<TaskDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/", GetAllByUserAsync)
            .WithName("GetTasks")
            .WithSummary("Lists all tasks of a user, newest first.")
            .Produces<IReadOnlyList<TaskDto>>(StatusCodes.Status200OK);

        group.MapGet("/{id:guid}", GetByIdAsync)
            .WithName("GetTask")
            .WithSummary("Reads one task.")
            .Produces<TaskDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateTask")
            .WithSummary("Updates the title, description and status of a task. Re-applying the current status is allowed. Sending the version returned by an earlier read makes a stale update fail with 409.")
            .Produces<TaskDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteTask")
            .WithSummary("Deletes a task.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return group;
    }

    /// <summary>
    /// Creates a task.
    /// </summary>
    /// <param name="request">Task content.</param>
    /// <param name="taskService">Application service.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>HTTP response with the created task.</returns>
    public static async Task<IResult> CreateAsync(
        CreateTaskRequest request,
        ITaskService taskService,
        CancellationToken cancellationToken)
    {
        var invalidRequest = await RequestValidation.ValidateAsync(request, cancellationToken);

        if (invalidRequest is not null)
        {
            return invalidRequest;
        }

        var task = await taskService.CreateAsync(request, cancellationToken);

        return Results.Created($"/api/tasks/{task.Id}", task);
    }

    /// <summary>
    /// Lists the tasks of a user.
    /// </summary>
    /// <param name="userId">Owner identifier.</param>
    /// <param name="taskService">Application service.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>HTTP response with the task list.</returns>
    public static async Task<IResult> GetAllByUserAsync(
        Guid userId,
        ITaskService taskService,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
        {
            return Results.Problem(
                detail: "Query parameter 'userId' is required.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var tasks = await taskService.GetAllByUserAsync(userId, cancellationToken);

        return Results.Ok(tasks);
    }

    /// <summary>
    /// Reads one task.
    /// </summary>
    /// <param name="id">Task identifier.</param>
    /// <param name="taskService">Application service.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>HTTP response with the task.</returns>
    public static async Task<IResult> GetByIdAsync(
        Guid id,
        ITaskService taskService,
        CancellationToken cancellationToken)
    {
        var task = await taskService.GetByIdAsync(id, cancellationToken);

        return Results.Ok(task);
    }

    /// <summary>
    /// Updates a task.
    /// </summary>
    /// <param name="id">Task identifier.</param>
    /// <param name="request">New task content.</param>
    /// <param name="taskService">Application service.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>HTTP response with the updated task.</returns>
    public static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateTaskRequest request,
        ITaskService taskService,
        CancellationToken cancellationToken)
    {
        var invalidRequest = await RequestValidation.ValidateAsync(request, cancellationToken);

        if (invalidRequest is not null)
        {
            return invalidRequest;
        }

        var task = await taskService.UpdateAsync(id, request, cancellationToken);

        return Results.Ok(task);
    }

    /// <summary>
    /// Deletes a task.
    /// </summary>
    /// <param name="id">Task identifier.</param>
    /// <param name="taskService">Application service.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>HTTP response.</returns>
    public static async Task<IResult> DeleteAsync(
        Guid id,
        ITaskService taskService,
        CancellationToken cancellationToken)
    {
        await taskService.DeleteAsync(id, cancellationToken);

        return Results.NoContent();
    }
}
