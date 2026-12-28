# Permissions

What a signed-in user may do. The application has one list of permissions, the libraries store who has which, and every
endpoint names the one it needs.

- An account holds a list of permissions, given by an administrator, the settings or a group of the company directory.
- A permission can include others. Who holds it has all that it includes, through any number of steps.
- Everybody who is signed in has `Public`. `SuperAdmin` includes all others; in texts for people, somebody who has it is an
  administrator.

How people sign in, and who becomes the first administrator, is in [Sign-in](sign-in.md).

## Set them up

An enum, and next to it a tree that says for each permission which ones it includes directly:

```csharp
/// <summary>What people may do. The names are stored in the database.</summary>
public enum Permission
{
    /// <summary>Signing in, and everything without a stronger requirement. Everybody has it.</summary>
    Public,

    /// <summary>The page of the users: accounts, their permissions, whether they are disabled.</summary>
    UserReader,

    /// <summary>Disable, enable and delete accounts that hold nothing but Public, and make links for a new password.</summary>
    UserAdmin,

    /// <summary>Everything. Only this one gives and takes permissions.</summary>
    SuperAdmin
}

public static class PermissionTree
{
    public static readonly IReadOnlyDictionary<Permission, Permission[]> Includes = new Dictionary<Permission, Permission[]>
    {
        [Permission.Public] = [],
        [Permission.UserReader] = [Permission.Public],
        [Permission.UserAdmin] = [Permission.UserReader]
    };
}
```

```csharp
builder.Services.Common().AddAccounts<ErrorCode, AppDb, Permission>(builder.Configuration, "BookStore", MapError, PermissionTree.Includes);
```

The four names above have to be there, because the library uses them. `SuperAdmin` has no line: it includes all others by
itself, also those that come later.

An application with **CommonLibraries.Administration** needs four more. Each opens one page of the administration; its settings
page is for `SuperAdmin`.

| Permission | Opens |
|---|---|
| `AuditReader` | The audit: who changed what |
| `ErrorAuditReader` | The errors of the API |
| `LogFilesReader` | The log files |
| `StatusReader` | The status of the application and its servers |

```csharp
[Permission.AuditReader] = [Permission.Public],
[Permission.ErrorAuditReader] = [Permission.Public],
[Permission.LogFilesReader] = [Permission.Public],
[Permission.StatusReader] = [Permission.Public]
```

A permission of the application can include them: `[Permission.ShopManager] = [Permission.AuditReader, Permission.StatusReader]`.

## Use them

```csharp
[Authorize(nameof(Permission.UserReader))]                                      // a controller, one of its methods, or a hub
app.MapGet("/stock", GetStock).RequireAuthorization(nameof(Permission.StockReader));   // an endpoint without a controller

if (User.HasPermission(Permission.StockAdmin))                                  // code that does more for some users
```

Without the permission the answer is 403, and 401 when nobody is signed in.

| Request | Answer |
|---|---|
| `GET api/account/me` | `permissions` has all that the user holds, the included ones too, so a page looks for one name |
| `GET api/account/permissions` | every permission in the order of the enum, each with all that it includes. Needs `UserReader` |

A change counts at the next request of the user, on every server. An open SignalR connection closes when its user has lost a
permission, within `LoginSettings:SessionCheckInterval`; a new permission counts there after connecting again.

## Give and take them

The page of the users needs these requests:

| Request | Needs | What it does |
|---|---|---|
| `GET api/account/users` | `UserReader` | One page of the accounts. `search` looks at the user name, the display name and the email address; `orderBy` is `UserName`, `DisplayName` or `Created`, with `orderByAsc`; `offset` and `count` (50 without it, at most 200) |
| `PUT api/account/users/{id}/permissions` | `SuperAdmin` | Replaces the permissions that administrators gave: `{ "permissions": ["StockAdmin"] }`. What another one of the list includes is not stored |
| `PUT api/account/users/{id}/disabled` | `UserAdmin` | `{ "disabled": true }` signs the user out everywhere and ends all links that were sent. `false` lets them sign in again |
| `POST api/account/users/{id}/reset-link` | `UserAdmin` | Makes a link to a new password that works once, for one hour. For somebody who gets no emails: the administrator hands it over |

- An account that holds more than `Public` can only be changed with `SuperAdmin`. Otherwise somebody with `UserAdmin` could make a
  link to a new password for an administrator, and become one.
- An account of the list has `permissions`, which administrators gave, and `permissionsFromDirectory`, which come from the
  settings or a group of the company directory. The second ones can only be changed there.
- There is always an administrator who can sign in. Whoever takes the permission from the last one, or disables that account,
  gets `AccountError.LastAdministrator` (409). Of two administrators who remove each other at the same moment, one stays. When the
  settings or the directory would take it from the last one, the account keeps it until there is another, and the log warns.
- Each change raises an `AccountEvent` with the administrator who made it, for listeners such as an audit.

## Add a permission

For example one for people who may see the stock, and one for those who change it:

1. Add the values to the enum, each with a comment that says what it allows. The place in the enum is the place in lists;
   nothing depends on the number.

   ```csharp
   /// <summary>See the stock.</summary>
   StockReader,

   /// <summary>Change the stock.</summary>
   StockAdmin,
   ```

2. Add their lines to `PermissionTree`. They can include permissions of the libraries and of the application.

   ```csharp
   [Permission.StockReader] = [Permission.Public],
   [Permission.StockAdmin] = [Permission.StockReader]
   ```

3. When the application has a page for its users, add the name and a sentence about each permission to its texts.

Everything else follows: the policy for `[Authorize]`, both answers above, `SuperAdmin`, and the settings of the company
directory. No migration is needed.

## Mistakes stop the start

Each with a sentence that says what to do:

- `Public`, `UserReader`, `UserAdmin` or `SuperAdmin` is missing, or one of the four that the administration needs.
- A permission has no line in the tree, or the tree has one that the enum does not have.
- Permissions include each other in a circle.
- `SuperAdmin` has a line or is included by another one, or `Public` includes something.
- Two permissions have the same number, or their names differ only in upper and lower case.
- `LoginSettings:Directory:PermissionGroups` names one that the application does not have.

## Rename or remove a permission

The database has the names. One that the application does not know gives nothing, and the log has a warning, so nobody gets
more than before. After renaming, the users would lose it. Rename the stored ones in a migration of the same release:

```csharp
migrationBuilder.Sql("UPDATE AccountPermissions SET Permission = 'StockAdmin' WHERE Permission = 'StockManager'");
```

PostgreSQL needs the names in quotes (`"AccountPermissions"`, `"Permission"`), and a schema of its own goes in front of the
table. For one that was removed, delete its rows the same way. Tell installations about both: the old name may be in their
`PermissionGroups`, which stops the start.
