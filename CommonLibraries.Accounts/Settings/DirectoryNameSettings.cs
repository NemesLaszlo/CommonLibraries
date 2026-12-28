namespace CommonLibraries.Accounts.Settings;

/// <summary>
/// What the directory calls things. Each is null by default, which means the usual name of the directory's type; the comments
/// have it for Active Directory first and for OpenLDAP second.
/// </summary>
internal class DirectoryNameSettings
{
    /// <summary>
    /// The filter that finds people only: <c>(&amp;(objectCategory=person)(objectClass=user))</c> or <c>(objectClass=person)</c>.
    /// </summary>
    public string? UserFilter { get; set; }

    /// <summary>The attribute with the login name: <c>sAMAccountName</c> or <c>uid</c>.</summary>
    public string? UserName { get; set; }

    /// <summary>
    /// The attribute with an id that never changes: <c>objectGUID</c> or <c>entryUUID</c>. Do not change this setting later:
    /// everybody would get a new account.
    /// </summary>
    public string? Id { get; set; }

    /// <summary>The attribute with the name to show: <c>displayName</c> or <c>cn</c>.</summary>
    public string? DisplayName { get; set; }

    /// <summary>The attribute with the email address: <c>mail</c> in both. What it says counts as confirmed.</summary>
    public string? Email { get; set; }

    /// <summary>
    /// The attribute that tells who is disabled: <c>userAccountControl</c> or <c>pwdAccountLockedTime</c>. Another one, such as
    /// <c>nsAccountLock</c>, has to be <c>TRUE</c> for those who are. The service account has to be able to read it: in OpenLDAP a
    /// missing value means that the person is not disabled.
    /// </summary>
    public string? Disabled { get; set; }

    /// <summary>
    /// The attribute of a group with its members: for OpenLDAP <c>member</c>, <c>uniqueMember</c> and <c>memberUid</c> together.
    /// Active Directory does not use this setting.
    /// </summary>
    public string? GroupMember { get; set; }
}
