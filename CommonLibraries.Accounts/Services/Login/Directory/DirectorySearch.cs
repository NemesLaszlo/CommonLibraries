using System.Buffers.Binary;
using System.DirectoryServices.Protocols;
using System.Globalization;
using CommonLibraries.Accounts.Settings;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>What the service account finds out over one connection.</summary>
internal sealed class DirectorySearch(DirectoryConnection connection, DirectoryLoginSettings settings, DirectoryNames names)
{
    // Follows a group into the groups that it is in.
    private const string MemberOfInChain = "memberOf:1.2.840.113556.1.4.1941:";
    private const string Anything = "(objectClass=*)";

    /// <summary>
    /// The entries with a login name. Active Directory takes <c>jose</c> for <c>josé</c> too, and LDAP two spaces for one. Whoever
    /// types it that way finds nobody: limits count a name as it was typed, so other spellings would give more attempts.
    /// </summary>
    public IReadOnlyList<SearchResultEntry> PeopleNamed(string userName)
    {
        var form = ComparisonForm.Of(userName);
        return [.. people(names.ByUserName(userName.Trim())).Where(p => p.TextsOf(names.UserName).Any(n => ComparisonForm.Of(n) == form))];
    }

    /// <summary>
    /// The only entry with a login name, or null. Unlike <see cref="PeopleNamed"/>, it is null also when another entry has a name that the
    /// directory takes for the same.
    /// </summary>
    public SearchResultEntry? PersonNamed(string userName) => people(names.ByUserName(userName.Trim())) is [var only] ? only : null;

    /// <summary>True when this person has the login name, and nobody else in the directory does.</summary>
    public bool IsOnlyNameOf(string userName, SearchResultEntry person) =>
        PersonNamed(userName) is { } only && names.IdOf(only) is { } id && id == names.IdOf(person);

    /// <summary>The entry with an id, or null.</summary>
    public SearchResultEntry? PersonWithId(string id) =>
        names.ById(id) is { } filter && people(filter) is [var person] && person.TextOf(names.UserName) != null ? person : null;

    /// <summary>The entry with a security identifier of Active Directory, such as <c>S-1-5-21-1-2-3-1104</c>, or null.</summary>
    public SearchResultEntry? PersonWithSid(string sid) =>
        people(LdapFilter.All(names.UserFilter, LdapFilter.IsEqual("objectSid", sid))) is [var person] && person.TextOf(names.UserName) != null
            ? person
            : null;

    /// <summary>
    /// Those whom Active Directory can mean by <c>name@domain</c>: it takes a login name and a principal name for it. They are looked for in
    /// the whole domain, because somebody outside of <c>LdapRoot</c> can have the name too. Not all of them have to be people.
    /// </summary>
    public IReadOnlyList<SearchResultEntry> EntriesWithPrincipal(string name, string domain)
    {
        const string principal = "userPrincipalName";
        return connection.Search(DomainName.RootOf(domain), SearchScope.Subtree, LdapFilter.Any(LdapFilter.IsEqual("sAMAccountName", name),
            LdapFilter.IsEqual(principal, name), LdapFilter.IsEqual(principal, $"{name}@{domain}")), most: 2, names.OfPerson);
    }

    /// <summary>True when there is an entry with this distinguished name.</summary>
    public bool Exists(string distinguishedName) => entry(distinguishedName, Anything) != null;

    /// <summary>True when there is a group with this name, in one of the forms that the settings accept.</summary>
    public bool HasGroup(string group) => distinguishedNameOf(group) is { } name && Exists(name);

    /// <summary>Those of the groups that the person is a member of, as the settings write them.</summary>
    /// <param name="person">The entry of the person.</param>
    /// <param name="userName">The login name, for groups that list these; null when it is not only that of this person.</param>
    /// <param name="groups">Groups from the settings.</param>
    public IReadOnlyList<string> GroupsOf(SearchResultEntry person, string? userName, IReadOnlyCollection<string> groups)
    {
        if (groups.Count == 0)
            return [];
        if (settings.Type != DirectoryType.ActiveDirectory)
            return names.GroupOf(person.DistinguishedName, userName) is { } filter
                ? [.. groups.Where(g => entry(distinguishedNameOf(g)!, filter) != null)]
                : [];
        string[] members = primaryGroupOf(person) is { } primary ? [person.DistinguishedName, primary] : [person.DistinguishedName];
        return [.. groups.Where(g => distinguishedNameOf(g) is { } group && members.Any(m => entry(m,
            LdapFilter.Any(LdapFilter.IsEqual("distinguishedName", group), LdapFilter.IsEqual(MemberOfInChain, group))) != null))];
    }

    /// <summary>
    /// Finds a group of Active Directory by <c>DOMAIN\Name</c>, anywhere in the domain, because groups are often not below
    /// <c>LdapRoot</c>. Everything else is a distinguished name already. Null when there is no such group.
    /// </summary>
    private string? distinguishedNameOf(string group)
    {
        // A distinguished name can have a \ too, but only behind the first =.
        if (settings.Type != DirectoryType.ActiveDirectory || group.Split('\\') is not [var domain, var name] || domain.Contains('='))
            return group;
        var root = rootOf(domain);
        return root != null && connection.Search(root, SearchScope.Subtree,
            LdapFilter.All("(objectCategory=group)", LdapFilter.IsEqual("sAMAccountName", name)), most: 2, "objectClass") is [var found]
            ? found.DistinguishedName
            : null;
    }

    /// <summary>The top entry of the domain with this short name. The directory lists its domains in the configuration.</summary>
    private string? rootOf(string domain)
    {
        const string configuration = "configurationNamingContext", root = "nCName";
        return entry("", Anything, configuration)?.TextOf(configuration) is { } place
            && connection.Search($"CN=Partitions,{place}", SearchScope.OneLevel,
                LdapFilter.All("(objectClass=crossRef)", LdapFilter.IsEqual("nETBIOSName", domain)), most: 2, root) is [var found]
            ? found.TextOf(root)
            : null;
    }

    /// <summary>
    /// In Active Directory everybody has a primary group, mostly "Domain Users", which no list of members shows. The person has
    /// only its number; the rest of its id is the same as in that of the person.
    /// </summary>
    private string? primaryGroupOf(SearchResultEntry person)
    {
        const string sid = "objectSid", primaryGroup = "primaryGroupID";
        if (entry(person.DistinguishedName, Anything, sid, primaryGroup) is not { } ids || ids.BytesOf(sid) is not { Length: > 4 } id
            || !uint.TryParse(ids.TextOf(primaryGroup), NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            return null;
        BinaryPrimitives.WriteUInt32LittleEndian(id.AsSpan(^4), number);
        return entry($"<SID={Convert.ToHexString(id)}>", Anything)?.DistinguishedName;
    }

    // Two are enough to see that a name is not unique.
    private IReadOnlyList<SearchResultEntry> people(string filter) =>
        connection.Search(settings.LdapRoot!, SearchScope.Subtree, filter, most: 2, names.OfPerson);

    private SearchResultEntry? entry(string distinguishedName, string filter, params string[] attributes) =>
        connection.Search(distinguishedName, SearchScope.Base, filter, most: 1, attributes is [] ? ["objectClass"] : attributes) is [var found]
            ? found
            : null;
}
