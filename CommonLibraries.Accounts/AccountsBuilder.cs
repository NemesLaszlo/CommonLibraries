using CommonLibraries.Accounts.Requests;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Accounts;

/// <summary>What an application can add to the accounts.</summary>
public class AccountsBuilder
{
    private readonly IServiceCollection _services;

    internal AccountsBuilder(IServiceCollection services) => _services = services;

    /// <summary>The type of the application's own fields.</summary>
    internal Type FieldsType { get; private set; } = typeof(NoFields);

    /// <summary>
    /// Adds the application's own fields to an account, such as a birth date. Without it there are none, and a registration that
    /// sends some is refused.
    /// </summary>
    /// <typeparam name="TFields">The fields, as the registration sends them.</typeparam>
    /// <typeparam name="TProfile">Checks and saves them.</typeparam>
    public AccountsBuilder UseProfile<TFields, TProfile>() where TFields : class where TProfile : class, IAccountProfile<TFields>
    {
        _services.AddScoped<IAccountProfile<TFields>, TProfile>();
        _services.AddScoped<IOwnFields, OwnFields<TFields>>();
        FieldsType = typeof(TFields);
        return this;
    }

    /// <summary>
    /// Lets the settings switch on the logins that make sense inside a company only: <c>LoginSettings:Directory</c>,
    /// <c>LoginSettings:Windows</c> and <c>LoginSettings:OAuthSettings:Okta</c>. Without this call, the start stops when one of them is on.
    /// </summary>
    public AccountsBuilder AllowCompanyLogins()
    {
        _services.AddSingleton<CompanyLogins>();
        return this;
    }

    /// <summary>
    /// Sends the emails that confirm an address or reset a password. While <see cref="IAccountMailSender.CanSend"/> is true, the
    /// setting <c>HttpSettings:PublicUrl</c> is needed, except in Development.
    /// </summary>
    public AccountsBuilder SendMailWith<TMail>() where TMail : class, IAccountMailSender
    {
        _services.AddScoped<IAccountMailSender, TMail>();
        return this;
    }
}

/// <summary>Registered when the application supports the logins of a company.</summary>
internal sealed class CompanyLogins;
