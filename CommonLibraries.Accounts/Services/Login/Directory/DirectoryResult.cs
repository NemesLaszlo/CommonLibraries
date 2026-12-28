using System.Diagnostics.CodeAnalysis;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>An answer, with the person when there is one to sign in.</summary>
internal sealed record DirectoryResult(DirectoryAnswer Answer, DirectoryUser? User = null)
{
    /// <summary>True when <see cref="User"/> may sign in.</summary>
    [MemberNotNullWhen(true, nameof(User))]
    public bool IsFound => User != null;

    /// <summary>With <see cref="DirectoryAnswer.WrongPassword"/>: the <see cref="DirectoryUser.Id"/> of the person.</summary>
    public string? PersonId { get; init; }

    /// <summary>
    /// With <see cref="DirectoryAnswer.NoAnswer"/>: true when the password may have reached the directory, which then counts a wrong one.
    /// </summary>
    public bool MayHavePassword { get; init; }
}
