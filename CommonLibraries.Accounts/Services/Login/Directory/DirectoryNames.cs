using System.DirectoryServices.Protocols;
using System.Globalization;
using CommonLibraries.Accounts.Settings;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>What the directory calls things, and how to read them from an entry.</summary>
internal sealed record DirectoryNames(string UserFilter, string UserName, string Id, string DisplayName, string Email, string Disabled,
    IReadOnlyList<string> GroupMembers)
{
    /// <summary>In Active Directory, the end of an account, in the format of Windows for times; 0 or the highest number for never.</summary>
    public const string Expires = "accountExpires";

    // These three have a format of their own.
    private const string ObjectGuid = "objectGUID";
    private const string AccountControl = "userAccountControl";
    private const int DisabledFlag = 2;

    /// <summary>What <c>pwdAccountLockedTime</c> has when only an administrator can unlock the person. Other times end by themselves.</summary>
    private const string LockedForGood = "000001010000Z";

    /// <summary>Lists user names, where the other attributes for members list entries.</summary>
    private const string MemberUid = "memberUid";

    /// <summary>The attributes that <see cref="IdOf"/> and the other methods read.</summary>
    public string[] OfPerson => [UserName, Id, DisplayName, Email, Disabled, Expires];

    /// <summary>The usual names of the directory's type, with those from the settings in their place.</summary>
    public static DirectoryNames Of(DirectoryLoginSettings settings)
    {
        var usual = settings.Type == DirectoryType.ActiveDirectory
            ? new DirectoryNames("(&(objectCategory=person)(objectClass=user))", "sAMAccountName", ObjectGuid, "displayName", "mail",
                AccountControl, ["member"])
            : new DirectoryNames("(objectClass=person)", "uid", "entryUUID", "cn", "mail", "pwdAccountLockedTime",
                ["member", "uniqueMember", MemberUid]);
        var own = settings.Names;
        return new DirectoryNames(either(own.UserFilter, usual.UserFilter), either(own.UserName, usual.UserName), either(own.Id, usual.Id),
            either(own.DisplayName, usual.DisplayName), either(own.Email, usual.Email), either(own.Disabled, usual.Disabled),
            string.IsNullOrWhiteSpace(own.GroupMember) ? usual.GroupMembers : [own.GroupMember.Trim()]);
    }

    /// <summary>Finds somebody by the login name.</summary>
    public string ByUserName(string userName) => LdapFilter.All(UserFilter, LdapFilter.IsEqual(UserName, userName));

    /// <summary>Finds somebody by what <see cref="IdOf"/> gave; null when it cannot be an id of this directory.</summary>
    public string? ById(string id)
    {
        if (!isSame(Id, ObjectGuid))
            return LdapFilter.All(UserFilter, LdapFilter.IsEqual(Id, id));
        return Guid.TryParse(id, out var guid) ? LdapFilter.All(UserFilter, LdapFilter.IsEqual(Id, guid.ToByteArray())) : null;
    }

    /// <summary>True when groups can list their members by login name.</summary>
    public bool HasMembersByName => GroupMembers.Any(m => isSame(m, MemberUid));

    /// <summary>
    /// Matches a group that lists the person as a member. Without a login name, only one that lists the entry; null when no group does that.
    /// </summary>
    public string? GroupOf(string distinguishedName, string? userName)
    {
        var filters = new List<string>();
        foreach (var attribute in GroupMembers)
            if ((isSame(attribute, MemberUid) ? userName : distinguishedName) is { } member)
                filters.Add(LdapFilter.IsEqual(attribute, member));
        return filters.Count == 0 ? null : LdapFilter.Any(filters);
    }

    /// <summary>
    /// The attribute that every person has but this entry does not show; null when all is well. The service account may not
    /// read it then, and going on could take a disabled person for one who is not.
    /// </summary>
    public string? MissingFrom(SearchResultEntry entry)
    {
        if (IdOf(entry) == null)
            return Id;
        return isSame(Disabled, AccountControl) && entry.TextOf(Disabled) == null ? Disabled : null;
    }

    /// <summary>The id as a text, or null when the entry does not show it.</summary>
    public string? IdOf(SearchResultEntry entry)
    {
        if (!isSame(Id, ObjectGuid))
            return entry.TextOf(Id);
        return entry.BytesOf(Id) is { Length: 16 } bytes ? new Guid(bytes).ToString() : null;
    }

    /// <summary>True when the person is disabled or the account has expired.</summary>
    public bool IsDisabled(SearchResultEntry entry, DateTimeOffset now) => isDisabled(entry.TextOf(Disabled)) || hasEnded(entry.TextOf(Expires), now);

    private bool isDisabled(string? value)
    {
        if (isSame(Disabled, AccountControl))
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var flags) && (flags & DisabledFlag) != 0;
        return value != null && (isSame(value, "TRUE") || value == LockedForGood);
    }

    private static bool hasEnded(string? value, DateTimeOffset now) =>
        long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var time) && time > 0 && time <= now.ToFileTime();

    private static string either(string? own, string usual) => string.IsNullOrWhiteSpace(own) ? usual : own.Trim();

    private static bool isSame(string one, string other) => one.Equals(other, StringComparison.OrdinalIgnoreCase);
}
