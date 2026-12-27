using CommonLibraries.Accounts.Database;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Accounts;

/// <summary>Connects the accounts with the application.</summary>
/// <typeparam name="TError">The application's error codes.</typeparam>
/// <typeparam name="TRegistration">The application's own fields of a registration.</typeparam>
public class AccountsBuilder<TError, TRegistration> where TError : struct, Enum where TRegistration : class
{
    private readonly IServiceCollection _services;
    private Func<AccountError, TError>? _mapError;
    private string[] _roles = [];

    internal AccountsBuilder(IServiceCollection services) => _services = services;

    /// <summary>Gives every <see cref="AccountError"/> a code of the application. Needed.</summary>
    public AccountsBuilder<TError, TRegistration> MapErrors(Func<AccountError, TError> map)
    {
        _mapError = map;
        return this;
    }

    /// <summary>Names the roles. Needed: the last one is the administrator.</summary>
    public AccountsBuilder<TError, TRegistration> Roles(params string[] roles)
    {
        _roles = roles;
        return this;
    }

    /// <summary>Checks and saves the application's own fields.</summary>
    public AccountsBuilder<TError, TRegistration> UseProfile<TProfile>() where TProfile : class, IAccountProfile<TRegistration>
    {
        _services.AddScoped<IAccountProfile<TRegistration>, TProfile>();
        return this;
    }

    /// <summary>
    /// Sends the emails that confirm an address or reset a password. While <see cref="IAccountMessages.CanSend"/> is true, the
    /// setting <c>LoginSettings:PublicUrl</c> is needed, except in Development.
    /// </summary>
    public AccountsBuilder<TError, TRegistration> SendMessagesWith<TMessages>() where TMessages : class, IAccountMessages
    {
        _services.AddScoped<IAccountMessages, TMessages>();
        return this;
    }

    internal IAccountErrors BuildErrors()
    {
        var map = _mapError ?? throw new InvalidOperationException("MapErrors is missing: the accounts need the application's error codes.");
        foreach (var error in Enum.GetValues<AccountError>())
            try
            {
                map(error);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"MapErrors has no code for {nameof(AccountError)}.{error}.", ex);
            }
        return new AccountErrors<TError>(map);
    }

    internal AccountsSetup BuildSetup()
    {
        if (_roles.Length == 0)
            throw new InvalidOperationException("Roles is missing: name at least the role of the administrators.");
        // [Authorize(Roles = "...")] splits its text at commas and ignores spaces around a name.
        var wrong = _roles.FirstOrDefault(r => string.IsNullOrWhiteSpace(r) || r != r.Trim() || r.Contains(',') || r.Length > AccountRole.MaxLength);
        if (wrong != null)
            throw new InvalidOperationException($"The role '{wrong}' needs another name: 1 to {AccountRole.MaxLength} characters, without commas " +
                "and without spaces around it.");
        // Some databases do not tell upper and lower case apart.
        if (_roles.Distinct(StringComparer.OrdinalIgnoreCase).Count() < _roles.Length)
            throw new InvalidOperationException("Two roles have the same name.");
        return new AccountsSetup([.. _roles]);
    }
}

/// <summary>What the application chose in code, next to what the settings say.</summary>
/// <param name="Roles">The roles; the last one is the administrator.</param>
internal sealed record AccountsSetup(IReadOnlyList<string> Roles);
