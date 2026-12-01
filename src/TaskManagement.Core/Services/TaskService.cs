using FluentValidation;
using Microsoft.Extensions.Logging;
using TaskManagement.Core.Abstractions;
using TaskManagement.Core.DTOs;
using TaskManagement.Core.Exceptions;
using TaskManagement.Core.Entities;
using TaskManagement.Core.Repositories;

namespace TaskManagement.Core.Services;

/// <summary>
/// Use-case implementation for managing user tasks: create, read, update, delete.
/// Owns the transactional boundary between the database write and the integration event,
/// so an event is published only after the change has been committed.
/// </summary>
public sealed class TaskService : ITaskService
{
    private readonly ITaskRepository _repository;
    private readonly ITaskEventPublisher _publisher;
    private readonly ILogger<TaskService> _logger;

    /// <summary>
    /// Initializes the service with its collaborators.
    /// </summary>
    /// <param name="repository">Task storage.</param>
    /// <param name="publisher">Task lifecycle event publisher.</param>
    /// <param name="logger">Logger.</param>
    public TaskService(
        ITaskRepository repository,
        ITaskEventPublisher publisher,
        ILogger<TaskService> logger)
    {
        _repository = repository;
        _publisher = publisher;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<TaskDto> CreateAsync(CreateTaskRequest request, CancellationToken cancellationToken = default)
    {
        var task = new TaskItem(request.UserId, request.Title, request.Description, request.Status);

        await _repository.AddAsync(task, cancellationToken);
        await PublishSafelyAsync(
            () => _publisher.PublishCreatedAsync(task, cancellationToken),
            $"created task {task.Id}",
            cancellationToken);

        _logger.LogInformation("Task {TaskId} of user {UserId} created with status {Status}.",
            task.Id, task.UserId, task.Status);

        return TaskDto.FromEntity(task);
    }

    /// <inheritdoc />
    public async Task<TaskDto> GetByIdAsync(Guid taskId, CancellationToken cancellationToken = default)
    {
        var task = await _repository.GetByIdAsync(taskId, cancellationToken)
            ?? throw new TaskNotFoundException(taskId);

        return TaskDto.FromEntity(task);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TaskDto>> GetAllByUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var tasks = await _repository.GetAllByUserAsync(userId, cancellationToken);

        return tasks.Select(TaskDto.FromEntity).ToArray();
    }

    /// <inheritdoc />
    public async Task<TaskDto> UpdateAsync(Guid taskId, UpdateTaskRequest request, CancellationToken cancellationToken = default)
    {
        var task = await _repository.GetByIdAsync(taskId, cancellationToken)
            ?? throw new TaskNotFoundException(taskId);

        // A client that read the task knows its version; when the request carries that version and
        // it no longer matches the stored one, somebody else already changed the task.
        if (request.Version.HasValue && request.Version.Value != task.Version)
        {
            throw new TaskConcurrencyException(task.Id);
        }

        var previousStatus = task.Status;

        try
        {
            task.Update(request.Title, request.Description, request.Status);
        }
        catch (ValidationException exception)
        {
            throw new TaskValidationException(exception);
        }

        await _repository.UpdateAsync(task, cancellationToken);
        await PublishSafelyAsync(
            () => _publisher.PublishUpdatedAsync(task, previousStatus, cancellationToken),
            $"updated task {task.Id}",
            cancellationToken);

        _logger.LogInformation("Task {TaskId} updated: status {PreviousStatus} -> {Status}.",
            task.Id, previousStatus, task.Status);

        return TaskDto.FromEntity(task);
    }

    /// <inheritdoc />
    public async Task DeleteAsync(Guid taskId, CancellationToken cancellationToken = default)
    {
        var task = await _repository.GetByIdAsync(taskId, cancellationToken)
            ?? throw new TaskNotFoundException(taskId);

        await _repository.DeleteAsync(task.Id, cancellationToken);
        await PublishSafelyAsync(
            () => _publisher.PublishDeletedAsync(task, cancellationToken),
            $"deleted task {task.Id}",
            cancellationToken);

        _logger.LogInformation("Task {TaskId} of user {UserId} deleted.", task.Id, task.UserId);
    }

    /// <summary>
    /// Publishes an integration event without letting a broker outage corrupt the committed
    /// database state: the primary write already succeeded, so a publish failure is logged
    /// and reported instead of rolling back or crashing the request.
    /// </summary>
    private async Task PublishSafelyAsync(Func<Task> publish, string subject, CancellationToken cancellationToken)
    {
        try
        {
            await publish();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to publish the event for {Subject}.", subject);
            throw new TaskEventPublicationException(subject, exception);
        }
    }
}
