namespace TaskManagement.Core.Entities;

/// <summary>
/// A user task aggregate.
/// Named <c>TaskItem</c> (not <c>Task</c>) so it never collides with
/// <see cref="System.Threading.Tasks.Task"/> in asynchronous signatures.
/// </summary>
public class TaskItem
{
    /// <summary>Maximum allowed length of the task title.</summary>
    public const int MaxTitleLength = 200;

    /// <summary>Maximum allowed length of the task description.</summary>
    public const int MaxDescriptionLength = 4000;

    /// <summary>
    /// Task identifier. Exposed with a private setter so the value survives EF Core materialization
    /// and can be cloned by <c>with</c> expressions when an update is validated.
    /// </summary>
    public Guid Id { get; private set; }

    /// <summary>Task title.</summary>
    public string Title { get; private set; }

    /// <summary>Task description.</summary>
    public string Description { get; private set; }

    /// <summary>Current task status.</summary>
    public TaskItemStatus Status { get; private set; }

    /// <summary>Identifier of the user who owns the task.</summary>
    public Guid UserId { get; private set; }

    /// <summary>Creation timestamp in UTC.</summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>Last modification timestamp in UTC.</summary>
    public DateTime UpdatedAt { get; private set; }

    /// <summary>Row version used for optimistic concurrency control. Starts at 1 and increases by one on every accepted change.</summary>
    public int Version { get; private set; }

    /// <summary>Constructor used by EF Core only. Do not use from application code.</summary>
#pragma warning disable CS8618 // Properties are populated by EF Core when the entity is loaded.
    private TaskItem()
#pragma warning restore CS8618
    {
    }

    /// <summary>
    /// Creates a new task.
    /// </summary>
    /// <param name="userId">Identifier of the user who owns the task.</param>
    /// <param name="title">Task title.</param>
    /// <param name="description">Task description.</param>
    /// <param name="status">Initial status. Defaults to <see cref="TaskItemStatus.New"/>.</param>
    /// <exception cref="FluentValidation.ValidationException">Task content failed validation.</exception>
    public TaskItem(Guid userId, string title, string description, TaskItemStatus status = TaskItemStatus.New)
    {
        if (userId == Guid.Empty)
        {
            throw new FluentValidation.ValidationException("User identifier is required.");
        }

        Id = Guid.NewGuid();
        UserId = userId;
        Title = title;
        Description = description;
        Status = status;
        CreatedAt = DateTime.UtcNow;
        UpdatedAt = CreatedAt;
        Version = 1;

        ValidateOrThrow();
    }

    /// <summary>
    /// Changes the task title.
    /// </summary>
    /// <param name="title">New title.</param>
    public void Rename(string title)
    {
        Title = title;
        TouchAndValidate();
    }

    /// <summary>
    /// Changes the task description.
    /// </summary>
    /// <param name="description">New description.</param>
    public void ChangeDescription(string description)
    {
        Description = description;
        TouchAndValidate();
    }

    /// <summary>
    /// Moves the task to a new status.
    /// </summary>
    /// <param name="status">Target status.</param>
    /// <exception cref="FluentValidation.ValidationException">The requested status transition is not allowed.</exception>
    public void ChangeStatus(TaskItemStatus status)
    {
        if (!CanTransitionTo(status))
        {
            throw new FluentValidation.ValidationException(
                $"Invalid task status transition: {Status} -> {status}.");
        }

        Status = status;
        Touch();
    }

    /// <summary>
    /// Updates title, description and status in a single operation.
    /// </summary>
    /// <param name="title">New title.</param>
    /// <param name="description">New description.</param>
    /// <param name="status">Target status.</param>
    public void Update(string title, string description, TaskItemStatus status)
    {
        // Candidate content is validated before the aggregate itself is assigned, so a rejected
        // update leaves the task exactly as it was and no row version is wasted.
        var candidate = new UpdateCandidate(title, description);
        var result = new Validation.UpdateCandidateValidator().Validate(candidate);

        if (!result.IsValid)
        {
            throw new FluentValidation.ValidationException(result.Errors);
        }

        if (!CanTransitionTo(status))
        {
            throw new FluentValidation.ValidationException(
                $"Invalid task status transition: {Status} -> {status}.");
        }

        Title = title;
        Description = description;
        Status = status;
        Touch();
    }

    /// <summary>
    /// Reports whether the transition from the current status to the target status is allowed.
    /// Re-applying the current status is allowed: it is an idempotent no-op, which is what a repeated
    /// PUT of the same representation asks for. A completed task cannot be reopened.
    /// </summary>
    /// <param name="target">Target status.</param>
    /// <returns><see langword="true"/> when the transition is allowed.</returns>
    public bool CanTransitionTo(TaskItemStatus target)
    {
        if (target == Status)
        {
            return true;
        }

        return target switch
        {
            TaskItemStatus.New => Status == TaskItemStatus.InProgress,
            TaskItemStatus.InProgress => Status == TaskItemStatus.New,
            TaskItemStatus.Done => Status == TaskItemStatus.New || Status == TaskItemStatus.InProgress,
            _ => false
        };
    }

    private void TouchAndValidate()
    {
        ValidateOrThrow();
        Touch();
    }

    private void Touch()
    {
        UpdatedAt = DateTime.UtcNow;
        Version++;
    }

    private void ValidateOrThrow()
    {
        var result = new Validation.TaskItemValidator().Validate(this);

        if (!result.IsValid)
        {
            throw new FluentValidation.ValidationException(result.Errors);
        }
    }

    /// <summary>
    /// Holds the content a pending update wants to apply, so validation can run before the
    /// aggregate is modified.
    /// </summary>
    /// <param name="Title">Candidate title.</param>
    /// <param name="Description">Candidate description.</param>
    public sealed record UpdateCandidate(string Title, string Description);
}
