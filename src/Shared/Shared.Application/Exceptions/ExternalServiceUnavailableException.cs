namespace Shared.Application.Exceptions;

/// <summary>
/// Thrown when another service cannot be reached (down, timing out or returning 5xx).
/// Mapped to HTTP 503 by the global exception middleware.
/// </summary>
public class ExternalServiceUnavailableException : Exception
{
    public string ServiceName { get; }

    public ExternalServiceUnavailableException(string serviceName, Exception? innerException = null)
        : base($"{serviceName} service is unavailable. Please try again later.", innerException)
    {
        ServiceName = serviceName;
    }
}
