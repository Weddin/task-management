namespace TaskManagement.Core.Exceptions;

/// <summary>
/// The database change succeeded but the integration event could not be delivered to the broker.
/// </summary>
public sealed class TaskEventPublicationException : ApplicationErrorException
{
    /// <summary>
    /// Initializes the error.
    /// </summary>
    /// <param name="subject">Description of the change whose event failed to publish.</param>
    /// <param name="innerException">Broker failure.</param>
    public TaskEventPublicationException(string subject, Exception innerException)
        : base($"The change ({subject}) was committed but its event could not be published.")
    {
        Subject = subject;
        InnerCause = innerException.Message;
    }

    /// <summary>Description of the committed change.</summary>
    public string Subject { get; }

    /// <summary>Message of the underlying broker failure.</summary>
    public string InnerCause { get; }
}
