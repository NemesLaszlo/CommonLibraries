namespace CommonLibraries.Accounts;

/// <summary>Stores the application's own fields of an account, such as a birth date.</summary>
/// <typeparam name="TRegistration">The fields, as the registration sends them.</typeparam>
public interface IAccountProfile<in TRegistration> where TRegistration : class
{
    /// <summary>
    /// Checks and saves the fields. It runs in the transaction of the account, so it has to use the registered context, and an
    /// exception takes the account back too.
    /// </summary>
    Task SaveAsync(Guid accountId, TRegistration fields, CancellationToken cancelToken);

    /// <summary>False when fields are missing, as for somebody who came from a directory or a provider.</summary>
    Task<bool> IsCompleteAsync(Guid accountId, CancellationToken cancelToken);
}
