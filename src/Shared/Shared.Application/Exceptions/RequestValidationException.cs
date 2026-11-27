namespace Shared.Application.Exceptions;

/// <summary>
/// Thrown when a query fails validation. Commands report validation failures through <c>Result</c> instead.
/// Mapped to HTTP 400 by the global exception middleware.
/// </summary>
public class RequestValidationException : Exception
{
    public RequestValidationException(string message) : base(message)
    {
    }
}
