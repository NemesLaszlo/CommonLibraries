using System.Text.Json.Serialization;

namespace CommonLibraries.Accounts.Services.Accounts;

/// <summary>The fields of an application that has none. A request that sends some is refused.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class NoFields;
