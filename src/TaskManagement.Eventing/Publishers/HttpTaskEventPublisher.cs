using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TaskManagement.Core.Abstractions;
using TaskManagement.Core.Entities;
using TaskManagement.Eventing.Contracts;

namespace TaskManagement.Eventing.Publishers;

/// <summary>
/// Hands the task event to the listener service over HTTP, which is the synchronous interaction between
/// services the specification asks for. A notification is a side effect of a task change that is already
/// committed, so a listener that is down, slow or rejecting the body is reported in the log instead of
/// turning a stored change into a failed request.
/// </summary>
public sealed class HttpTaskEventPublisher : ITaskEventPublisher, ITaskEventTransport
{
    /// <summary>Name of the <see cref="HttpClient"/> configured from <see cref="Configuration.TaskEventDeliveryOptions"/>.</summary>
    public const string ClientName = "task-event-listener";

    /// <summary>Path of the listener method that accepts a task event.</summary>
    public const string EventPath = "/api/task-events";

    private readonly HttpClient _httpClient;
    private readonly ILogger<HttpTaskEventPublisher> _logger;

    /// <summary>
    /// Serialization defaults of ASP.NET Core itself, so the JSON body the listener binds carries the same
    /// camelCase property names as the same event published to the queue.
    /// </summary>
    private static readonly JsonSerializerOptions EventJsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Initializes the publisher.
    /// </summary>
    /// <param name="httpClientFactory">Factory that provides the preconfigured listener client.</param>
    /// <param name="logger">Logger that reports notification problems.</param>
    /// <exception cref="ArgumentNullException">A collaborator is <see langword="null"/>.</exception>
    public HttpTaskEventPublisher(IHttpClientFactory httpClientFactory, ILogger<HttpTaskEventPublisher> logger)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(logger);

        _httpClient = httpClientFactory.CreateClient(ClientName);
        _logger = logger;
    }

    /// <inheritdoc />
    public Task PublishCreatedAsync(TaskItem task, CancellationToken cancellationToken = default)
        => PublishAsync(TaskChangedEventFactory.Create(task, previousStatus: null, TaskChangedEvent.CreatedType), cancellationToken);

    /// <inheritdoc />
    public Task PublishUpdatedAsync(TaskItem task, TaskItemStatus previousStatus, CancellationToken cancellationToken = default)
        => PublishAsync(TaskChangedEventFactory.Create(task, previousStatus, TaskChangedEvent.UpdatedType), cancellationToken);

    /// <inheritdoc />
    public Task PublishDeletedAsync(TaskItem task, CancellationToken cancellationToken = default)
        => PublishAsync(TaskChangedEventFactory.Create(task, previousStatus: null, TaskChangedEvent.DeletedType), cancellationToken);

    /// <inheritdoc />
    public async Task PublishAsync(TaskChangedEvent domainEvent, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _httpClient.PostAsJsonAsync(
                EventPath,
                domainEvent,
                EventJsonOptions,
                cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                _logger.LogDebug(
                    "The task event listener accepted the {ChangeType} event {EventId} of task {TaskId}.",
                    domainEvent.ChangeType,
                    domainEvent.EventId,
                    domainEvent.TaskId);

                return;
            }

            _logger.LogWarning(
                "The task event listener rejected the {ChangeType} event {EventId} of task {TaskId}: HTTP {StatusCode}.",
                domainEvent.ChangeType,
                domainEvent.EventId,
                domainEvent.TaskId,
                response.StatusCode);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The caller gave up on the whole operation, so there is nothing left to notify about.
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Could not notify the task event listener about the {ChangeType} event {EventId} of task {TaskId}. " +
                "The task change itself is stored.",
                domainEvent.ChangeType,
                domainEvent.EventId,
                domainEvent.TaskId);
        }
    }
}
