namespace CommonLibraries.Core.ErrorHandling;

/// <summary>The body of a failed response, for code that does not know the type of the application's codes.</summary>
internal interface IErrorResponse
{
    /// <summary>The name of the error code.</summary>
    string Code { get; }

    /// <summary>The text for the caller.</summary>
    string? Message { get; }
}
