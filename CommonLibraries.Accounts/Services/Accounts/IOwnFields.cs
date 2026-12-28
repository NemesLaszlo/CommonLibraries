namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>The application's own fields, for code that does not know their type. Not registered when there are none.</summary>
internal interface IOwnFields
{
    Task<bool> AreCompleteAsync(Guid accountId, CancellationToken cancelToken);
}
