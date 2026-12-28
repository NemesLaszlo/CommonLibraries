namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>Makes an account an administrator from the command line, for an installation in which nobody can sign in as one.</summary>
internal interface IAdministratorCommandService
{
    /// <summary>
    /// Gives the permission. It works whether the application runs or not, and also before its first start when the tables are there. The
    /// form for the first administrator is closed afterwards.
    /// </summary>
    /// <param name="userName">The user name. Upper case does not count.</param>
    /// <param name="enable">Enables the account too, when it is disabled.</param>
    /// <param name="cancelToken">Cancels the work.</param>
    /// <exception cref="InvalidOperationException">There is no such account, or it is disabled. Nothing was changed.</exception>
    Task<MadeAdministrator> MakeAdministratorAsync(string userName, bool enable, CancellationToken cancelToken);
}
