namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>How a question to the directory ended.</summary>
/// <param name="Time">When it ended.</param>
/// <param name="Answered">
/// True when the directory answered, also when it refused a password or did not know the person. False when it could not be
/// reached, did not answer in time, or could not be used, for example because it refuses the service account. The log tells why.
/// </param>
public sealed record DirectoryContact(DateTimeOffset Time, bool Answered);
