# Accounts

How an account is deleted, with the data that the application has of it, and how to get an administrator back.

## Delete an account

People delete their own account, administrators that of somebody else, and code of the application any. All three do the
same: the account goes with everything that belongs to it, in one transaction, or nothing changes.

| Request | Needs | What it does |
|---|---|---|
| `DELETE api/account/me` | signed in | Deletes the own account and signs out. `{ "password": "..." }` shows that it is the owner. An account without a password here needs no body, but a sign-in of the last five minutes |
| `DELETE api/account/users/{id}` | `UserAdmin` | Deletes the account of somebody else. One that holds more than `Public` needs `SuperAdmin` |

Both answer 204. The last administrator who can sign in cannot be deleted (`AccountError.LastAdministrator`, 409). Of two
administrators who delete themselves or each other at the same moment, one stays.

`IAccountService.DeleteAsync(accountId)` does it from code, without asking anybody, for example in a job that removes accounts
nobody has used for years. It protects the last administrator too.

## The data of the application

The library knows its own tables. For yours, write a class and name it when you add the accounts:

```csharp
builder.Services.Common().AddAccounts<ErrorCode, AppDb, Permission>(builder.Configuration, "BookStore", MapError, PermissionTree.Includes,
    accounts => accounts.DeleteDataWith<CustomerData>());
```

```csharp
public class CustomerData(AppDb db, IFileStore files) : IAccountDataEraser
{
    public async Task EraseRowsAsync(Guid accountId, CancellationToken cancelToken)
    {
        // Which files have to go, for the second method and for a job.
        var photos = await db.Photos.Where(p => p.AccountId == accountId).ToArrayAsync(cancelToken);
        db.FileCleanups.AddRange(photos.Select(p => new FileCleanup { OwnerId = accountId, File = p.File }));
        db.Photos.RemoveRange(photos);
        // Orders stay, without the customer.
        await db.Orders.Where(o => o.AccountId == accountId)
            .ExecuteUpdateAsync(set => set.SetProperty(o => o.AccountId, (Guid?)null), cancelToken);
    }

    public async Task EraseFilesAsync(Guid accountId, CancellationToken cancelToken)
    {
        foreach (var cleanup in await db.FileCleanups.Where(c => c.OwnerId == accountId).ToArrayAsync(cancelToken))
        {
            await files.DeleteAsync(cleanup.File, cancelToken);
            db.FileCleanups.Remove(cleanup);
            await db.SaveChangesAsync(cancelToken);
        }
    }
}
```

- `EraseRowsAsync` runs inside the transaction. Use the registered context, and no transaction of your own. What it leaves
  unsaved in the context is saved. When it throws, the account and all rows stay as they were.
- `EraseFilesAsync` runs after the commit, because a deleted file cannot be brought back. When it fails, the log has an error
  and the account is gone all the same. It is not called again: a job of the application has to look for what is left.
- An audit gets `AccountEventKind.Deleted` in the same transaction. The event has the id of the account and of the one who did
  it, null for code, and nothing else of the person.

## A forgotten table stops the deletion

Before the account goes, the library looks for rows that still have its id. When it finds one, nothing is deleted, the answer
is 500, and the log names the column, for example `Photos.AccountId`. It looks at:

- foreign keys to the account, unless the database deletes the row or empties the column by itself (`Cascade`, `SetNull`)
- columns without a foreign key whose name ends with `AccountId`. One with another name, such as `OwnerId` above, is not
  noticed

Give both kinds an index, or each deletion reads the whole table.

A column that keeps the id on purpose, such as that of an audit, has no foreign key and says so in the model:

```csharp
builder.Property(e => e.AccountId).KeepsDeletedAccount();
```

## What is on its way

- A request or a job that began before can still try to write. A row with a foreign key to the account waits, and is refused
  with an exception for which `IsForeignKeyViolation()` is true. On SQL Server it can be a deadlock instead (`IsDeadlock()`),
  which EF Core puts into an `InvalidOperationException`, so a `catch` for `DbUpdateException` alone is not enough. A row
  without a foreign key is stored, so a job of the application has to delete such rows. Prefer the foreign key.
- When others change rows of the account at the same moment, the library begins again, up to three times in all. After
  that the answer is `AccountError.DeletionBusy` (409), nothing is deleted, and the user can try again.
- Only one account is deleted at a time, and changes of permissions wait meanwhile. So keep `EraseRowsAsync` short, and leave
  files and calls to other systems to `EraseFilesAsync`.
- The server that deletes ends the sessions at once. The others notice within `LoginSettings:SessionCheckInterval`. Open
  SignalR connections close within the same time.

## The name is free again

Afterwards, anybody can register with the user name and the email address. They get nothing of the old account, because all
rows refer to its id, which never comes back. To reserve the name, the library would have to keep something of a person who
asked to be deleted. To keep somebody out, disable the account instead.

## Make an administrator from the command line

For an installation in which no administrator can sign in any more:

```bash
app accounts make-admin ada
```

It works while the application runs and when it is stopped, and a running one knows it at the next request. The command says
what it did, and ends with 0. When it changed nothing because something is wrong, it ends with 2.

- The account has to exist. The command takes its user name, not the email address. One with spaces needs quotation marks.
- A disabled account is refused. `--enable` enables it too.
- When the user cannot sign in with the settings as they are, for example because `LoginSettings:Local:Enabled` is off, the
  command names the setting.
- The form for the first administrator is closed afterwards.
- An audit gets `AccountEventKind.MadeAdministrator` without an actor, because the command line does not know who uses it.

The application adds the command next to [those of the database](database.md#commands):

```csharp
var command = CliHelper.Parse(args, options => options.AddAccountsCliOptions());
```
