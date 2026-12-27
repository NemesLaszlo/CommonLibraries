namespace CommonLibraries.Accounts;

/// <summary>Builds errors with the application's own codes, for code that does not know the type of these codes.</summary>
internal interface IAccountErrors
{
    AppException Create(AccountError error, string message, int statusCode, object? details = null);
}

internal sealed class AccountErrors<TError>(Func<AccountError, TError> map) : IAccountErrors where TError : struct, Enum
{
    public AppException Create(AccountError error, string message, int statusCode, object? details = null) =>
        new AppException<TError>(map(error), details, message, statusCode);
}
