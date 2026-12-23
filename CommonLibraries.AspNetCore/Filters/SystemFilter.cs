namespace CommonLibraries.AspNetCore.Filters;

/// <summary>The built-in filters.</summary>
public enum SystemFilter
{
    /// <summary>Declares JSON as the response type, for the responses and for the API description.</summary>
    ProducesJson,

    /// <summary>Logs every request and turns exceptions into error responses.</summary>
    ExceptionHandling,

    /// <summary>Refuses requests whose input is not valid.</summary>
    InputValidation
}
