namespace CommonLibraries;

/// <summary>One exception, ready for JSON.</summary>
public class ExceptionDTO
{
    /// <summary>The message of the exception.</summary>
    public required string Message { get; set; }

    /// <summary>The name of the exception's class.</summary>
    public required string Type { get; set; }

    /// <summary>The response body, when the exception is an <see cref="AppException"/>.</summary>
    public object? Details { get; set; }

    /// <summary>Where it was thrown.</summary>
    public string? StackTrace { get; set; }
}

/// <summary>
/// An exception with its inner exceptions, ready for JSON. It holds stack traces: use it for logs and in development, not
/// in the responses of a public API.
/// </summary>
public class ExceptionsDTO
{
    /// <summary>The exceptions, outermost first.</summary>
    public required ExceptionDTO[] Exceptions { get; init; }

    /// <summary>Lists <paramref name="exception"/> and its inner exceptions.</summary>
    public static ExceptionsDTO From(Exception exception)
    {
        var all = new List<ExceptionDTO>();
        for (var current = exception; current != null; current = current.InnerException)
            all.Add(new ExceptionDTO
            {
                Message = current.Message,
                Type = current.GetType().Name,
                StackTrace = current.StackTrace,
                Details = (current as AppException)?.BuildDto(null)
            });
        return new ExceptionsDTO { Exceptions = [.. all] };
    }
}
