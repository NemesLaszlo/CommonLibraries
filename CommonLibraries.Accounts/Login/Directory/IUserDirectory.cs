using System.Diagnostics.CodeAnalysis;
using CommonLibraries.Accounts.Models.Accounts;

namespace CommonLibraries.Accounts.Login.Directory;

/// <summary>The people in the LDAP server or Active Directory of <c>LoginSettings:Directory</c>.</summary>
internal interface IUserDirectory
{
    /// <summary>
    /// Checks a name and password. Never throws because of the directory: <see cref="DirectoryAnswer.NoAnswer"/> says that it
    /// could not be asked, and the log tells why.
    /// </summary>
    Task<DirectoryResult> SignInAsync(string userName, string password, CancellationToken cancelToken = default);

    /// <summary>
    /// Looks somebody up again by <see cref="DirectoryUser.Id"/>, also after a change of the name. Never
    /// <see cref="DirectoryAnswer.WrongPassword"/>.
    /// </summary>
    Task<DirectoryResult> FindAsync(string id, CancellationToken cancelToken = default);
}

/// <summary>What the directory says about somebody.</summary>
internal enum DirectoryAnswer
{
    /// <summary>The person may sign in, or stay signed in.</summary>
    Found,

    /// <summary>There is nobody, or nobody any more.</summary>
    NotFound,

    /// <summary>The person is disabled there, or the account has expired. A login does not check the password then.</summary>
    Disabled,

    /// <summary>The directory refused the password. That is also its answer for a person it has locked.</summary>
    WrongPassword,

    /// <summary>The directory cannot be reached, or refuses the service account. This says nothing about the person.</summary>
    NoAnswer
}

/// <summary>An answer, with the person when there is one to sign in.</summary>
internal sealed record DirectoryResult(DirectoryAnswer Answer, DirectoryUser? User = null)
{
    /// <summary>True when <see cref="User"/> may sign in.</summary>
    [MemberNotNullWhen(true, nameof(User))]
    public bool IsFound => User != null;
}

/// <summary>Somebody in the directory.</summary>
/// <param name="Id">Never changes, also when the name does.</param>
/// <param name="UserName">The login name as the directory writes it.</param>
/// <param name="DisplayName">The name to show, if there is one.</param>
/// <param name="Email">The email address, if there is one.</param>
/// <param name="Permissions">What follows from <c>AdminUsers</c> and <c>PermissionGroups</c>.</param>
internal sealed record DirectoryUser(string Id, string UserName, string? DisplayName, string? Email, IReadOnlyList<DirectoryPermission> Permissions);

/// <summary>A permission, and whether the settings or a group gave it.</summary>
internal sealed record DirectoryPermission(string Permission, AccountPermissionSource Source);
