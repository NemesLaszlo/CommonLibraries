namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>
/// Removes what the application has of an account that is being deleted, or takes the account out of rows that stay, such as orders.
/// Register it with <see cref="AccountsBuilder.DeleteDataWith{TEraser}"/>.
/// </summary>
public interface IAccountDataEraser
{
    /// <summary>
    /// Deletes or changes the rows. It runs in the transaction that deletes the account, so it has to use the registered context, and an
    /// exception keeps everything as it was. Changes that it leaves in the context are saved. When others have written at the same moment,
    /// it can run again, after nothing of the first time was kept.
    /// </summary>
    /// <remarks>
    /// Files cannot be taken back, so they are not for this method. Store here which ones have to go, for example in a table, and delete
    /// them in <see cref="EraseFilesAsync"/>.
    /// </remarks>
    Task EraseRowsAsync(Guid accountId, CancellationToken cancelToken);

    /// <summary>
    /// Deletes the files, after the account is gone for good. When it fails or the server stops before it, it is not called again: a job
    /// of the application has to finish the work, so it must do no harm to do it twice.
    /// </summary>
    Task EraseFilesAsync(Guid accountId, CancellationToken cancelToken) => Task.CompletedTask;
}
