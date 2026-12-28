using System.Diagnostics.CodeAnalysis;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>An answer, with the person when there is one to sign in.</summary>
internal sealed record DirectoryResult(DirectoryAnswer Answer, DirectoryUser? User = null)
{
    /// <summary>True when <see cref="User"/> may sign in.</summary>
    [MemberNotNullWhen(true, nameof(User))]
    public bool IsFound => User != null;
}
