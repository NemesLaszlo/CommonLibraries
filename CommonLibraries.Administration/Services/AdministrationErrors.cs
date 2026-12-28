using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Administration.Services;

internal sealed class AdministrationErrors<TError> : IAdministrationErrors where TError : struct, Enum
{
    private readonly Func<AdministrationError, TError> _map;

    /// <exception cref="InvalidOperationException">An error has no code.</exception>
    public AdministrationErrors(Func<AdministrationError, TError> map)
    {
        foreach (var error in Enum.GetValues<AdministrationError>())
            try
            {
                map(error);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"The application has no code for {nameof(AdministrationError)}.{error}.", ex);
            }
        _map = map;
    }

    public AppException Create(AdministrationError error, string message, object? details = null) =>
        new AppException<TError>(_map(error), details, message, statusOf(error));

    private static int statusOf(AdministrationError error) => error switch
    {
        AdministrationError.InvalidInput => StatusCodes.Status400BadRequest,
        AdministrationError.NotFound => StatusCodes.Status404NotFound,
        AdministrationError.ChangedMeanwhile => StatusCodes.Status409Conflict,
        _ => throw new ArgumentOutOfRangeException(nameof(error), error, "This error has no status code.")
    };
}
