using System.Text.Json.Serialization;

namespace CommonLibraries.Accounts.Requests;

/// <summary>The application's own fields, for code that does not know their type. Not registered when there are none.</summary>
internal interface IOwnFields
{
    Task<bool> AreCompleteAsync(Guid accountId, CancellationToken cancelToken);
}

internal sealed class OwnFields<TFields>(IAccountProfile<TFields> profile) : IOwnFields where TFields : class
{
    public Task<bool> AreCompleteAsync(Guid accountId, CancellationToken cancelToken) => profile.IsCompleteAsync(accountId, cancelToken);
}

/// <summary>The fields of an application that has none. A request that sends some is refused.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class NoFields;
