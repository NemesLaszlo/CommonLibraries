using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Accounts;

/// <summary>Builds errors with the application's own codes, for code that does not know the type of these codes.</summary>
internal interface IAccountErrors
{
    AppException Create(AccountError error, string message, object? details = null);
}

internal sealed class AccountErrors<TError> : IAccountErrors where TError : struct, Enum
{
    private readonly Func<AccountError, TError> _map;

    /// <exception cref="InvalidOperationException">An error has no code.</exception>
    public AccountErrors(Func<AccountError, TError> map)
    {
        foreach (var error in Enum.GetValues<AccountError>())
            try
            {
                map(error);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"The application has no code for {nameof(AccountError)}.{error}.", ex);
            }
        _map = map;
    }

    public AppException Create(AccountError error, string message, object? details = null) =>
        new AppException<TError>(_map(error), details, message, statusOf(error));

    private static int statusOf(AccountError error) => error switch
    {
        AccountError.NotSignedIn => StatusCodes.Status401Unauthorized,
        AccountError.NotAllowed or AccountError.ProfileIncomplete => StatusCodes.Status403Forbidden,
        AccountError.NotFound => StatusCodes.Status404NotFound,
        _ => throw new ArgumentOutOfRangeException(nameof(error), error, "This error has no status code.")
    };
}
