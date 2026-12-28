# Permissions

What a signed-in user may do. The application has one list of permissions, the libraries store who has which, and every
endpoint names the one it needs.

- An account holds a list of permissions, given by an administrator, the settings or a group of the company directory.
- A permission can include others. Who holds it has all that it includes, through any number of steps.
- Everybody who is signed in has `Public`. `SuperAdmin` includes all others; in texts for people, somebody who has it is an
  administrator.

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

- `Public`, `UserReader`, `UserAdmin` or `SuperAdmin` is missing.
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
