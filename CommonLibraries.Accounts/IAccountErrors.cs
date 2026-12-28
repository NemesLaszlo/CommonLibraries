namespace CommonLibraries.Accounts;

/// <summary>Builds errors with the application's own codes, for code that does not know the type of these codes.</summary>
internal interface IAccountErrors
{
    AppException Create(AccountError error, string message, object? details = null);

    /// <summary>For every reason why a name and a password do not let somebody in, so that nobody learns which one it is.</summary>
    AppException WrongPassword() => Create(AccountError.WrongPassword, "The user name or the password is not right");

    /// <summary>For every reason why a link does not work, so that nobody learns which one it is.</summary>
    AppException InvalidToken() => Create(AccountError.InvalidToken, "This link does not work any more. Ask for a new one");
}
