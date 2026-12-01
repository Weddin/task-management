namespace TaskManagement.Core.Exceptions;

/// <summary>
/// Base class for application-level errors that the API maps to an HTTP response.
/// </summary>
public abstract class ApplicationErrorException : Exception
{
    /// <summary>
    /// Initializes the error with a message.
    /// </summary>
    /// <param name="message">Error message.</param>
    protected ApplicationErrorException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes the error with a message and the lower level error that caused it.
    /// </summary>
    /// <param name="message">Error message.</param>
    /// <param name="innerCause">Cause of the error.</param>
    protected ApplicationErrorException(string message, Exception? innerCause)
        : base(message, innerCause)
    {
    }
}
