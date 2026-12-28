namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>
/// Hears what happens to accounts, for example to keep an audit. Register it with <c>AddScoped</c>; several may listen, and none
/// is needed.
/// </summary>
public interface IAccountEvents
{
    /// <summary>
    /// Called for each event, before the change is final. Rows that the listener adds to the registered context are saved with the
    /// change or not at all, so it does not save them itself. When it throws, the change is taken back.
    /// <see cref="AccountEventKind.SignInBlocked"/> comes without a change: there, a listener that throws is only logged.
    /// </summary>
    Task OnAccountEventAsync(AccountEvent accountEvent, CancellationToken cancelToken);
}
