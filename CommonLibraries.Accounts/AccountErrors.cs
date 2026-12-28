using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Accounts;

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
        AccountError.NotAllowed or AccountError.ProfileIncomplete or AccountError.EmailNotConfirmed
            or AccountError.SignInAgain => StatusCodes.Status403Forbidden,
        AccountError.NotFound => StatusCodes.Status404NotFound,
        // A wrong password is not 401, because that tells a page that its session has ended.
        AccountError.InvalidInput or AccountError.WrongPassword or AccountError.InvalidToken => StatusCodes.Status400BadRequest,
        AccountError.UserNameTaken or AccountError.EmailTaken or AccountError.LastAdministrator
            or AccountError.DeletionBusy => StatusCodes.Status409Conflict,
        AccountError.TooManyRequests => StatusCodes.Status429TooManyRequests,
        AccountError.DirectoryUnavailable => StatusCodes.Status503ServiceUnavailable,
        _ => throw new ArgumentOutOfRangeException(nameof(error), error, "This error has no status code.")
    };
}
