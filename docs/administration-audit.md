# Audit

Who changed what, and when: a list for administrators, with a search and a download. The library writes what happens to
accounts and to the server; the application adds its own entries with one line next to the change.

![The application changes a product and adds an entry. One save stores both in the same transaction. The audit page reads the entries, and the names of people from the accounts](diagrams/administration-audit.png)

An entry is saved together with the change it is about. So there is no change without its entry, and no entry about a change
that failed.

## Install

The audit is a part of **CommonLibraries.Administration**, which needs [accounts and their permissions](permissions.md).

1. Reference `CommonLibraries.Administration` in the project of the application.
2. Let the context that stores the accounts implement `IAdministrationDbContext` too, and add a migration for its tables:

   ```csharp
   public class AppDb(DbContextOptions<AppDb> options) : AppDbContext(options), IAccountsDbContext, IAdministrationDbContext
   {
       public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
       public DbSet<ApiError> ApiErrors => Set<ApiError>();
       public DbSet<StoredSetting> StoredSettings => Set<StoredSetting>();
       // ... the tables of the accounts and of the application
   }
   ```

3. Write down the kinds of entries that the application has. The names are stored, so never rename one:

   ```csharp
   public enum AuditKind
   {
       /// <summary>Somebody changed the price of a product.</summary>
       PriceChanged,

       /// <summary>The payment service reported that an order is paid.</summary>
       OrderPaid
   }
   ```

4. Two calls in `Program.cs`:

   ```csharp
   // After AddAccounts
   builder.Services.Common().AddAdministration<ErrorCode, AppDb>(builder.Configuration,
       error => error switch
       {
           AdministrationError.NotFound => ErrorCode.NotFound,
           AdministrationError.ChangedMeanwhile => ErrorCode.Conflict,
           _ => ErrorCode.InvalidInput
       },
       admin => admin.AddAuditKinds<AuditKind>());

   // After the migration and InitializeAccountsAsync, before the application runs.
   await app.Services.InitializeAdministrationAsync();
   ```

   The endpoints come with the `MapControllers()` that the application has already.
5. Give the people who may read the audit the permission `AuditReader`. `SuperAdmin` includes it.

No setting is needed. To change one, copy it from the
[sample](../CommonLibraries.Administration/appsettings.sample.json).

## Write an entry

`IAuditService` adds the entry to the context of the application. The next `SaveChangesAsync` saves it with the change:

```csharp
public class PriceService(AppDb db, IAuditService audit)
{
    public async Task SetPriceAsync(Guid productId, decimal price, CancellationToken cancelToken)
    {
        var product = await db.Products.SingleAsync(p => p.Id == productId, cancelToken);
        product.Price = price;
        audit.Add(AuditKind.PriceChanged, target: $"Product {product.Id}",
            changes: audit.ChangesOf(product, [nameof(Product.Price)]));
        await db.SaveChangesAsync(cancelToken);
    }
}
```

| Part | What to give |
|---|---|
| `kind` | What happened, a value of an enum that `AddAuditKinds<T>()` knows |
| `accountId` | The account it is about, when it is about a person |
| `target` | What else it is about, as a kind and an id: `Order 10042` |
| `changes` | The fields that changed. `ChangesOf` compares the named properties with the database, and leaves out those that are the same. Call it before the save |
| `actor` | Only when it is not the signed-in user of the request |

The actor is one of three:

```csharp
audit.Add(AuditKind.OrderPaid, target: $"Order {order.Id}", actor: AuditActor.Named("Stripe"));   // a service
audit.Add(AuditKind.PriceChanged, target: "Product 7", actor: AuditActor.Account(accountId));     // a method of a SignalR hub
audit.Add(AuditKind.PriceChanged, target: "Product 7", actor: AuditActor.Nobody);                 // a job, the command line
```

Four rules keep the audit right and free of private data:

- **A direct statement needs a transaction.** `ExecuteUpdateAsync` writes at once, the entry waits for the save. Put a
  transaction around both.
- **After a save that failed**, code that goes on with the same context first clears it with `ChangeTracker.Clear()`, and then
  adds the change and the entry again. Otherwise the old entry is saved later with something else.
- **Never the name of a person** in `target` or in `AuditActor.Named`: it would stay when the account is deleted. Give the
  id with `accountId`.
- **Name a field only when administrators may read its value.** For others, such as an email address, there is a second list:
  `audit.ChangesOf(member, [nameof(Member.City)], withoutValues: [nameof(Member.Email)])` says that the address changed, and
  not from what to what. A text that somebody wrote belongs into a field, never into `target`.

## What the library writes

| Kind | When | Changes |
|---|---|---|
| `ApplicationStarted`, `ApplicationStopped` | A server has started, or is stopping. After a crash there is no second one | |
| `AccountFirstAdministrator`, `AccountCreated` | An account was created | The first permissions |
| `AccountDisabled`, `AccountEnabled`, `AccountDeleted` | An administrator did it; people can also delete their own account | |
| `AccountPermissionsChanged` | Somebody got or lost permissions | `PermissionsAdded`, `PermissionsRemoved`, and in `PermissionSource` who gave them: `Administrator`, `Settings` or `Directory` |
| `AccountPasswordResetByAdministrator` | An administrator made a link to a new password | |
| `AccountSignInBlocked` | Somebody entered wrong passwords until they had to wait. Once a day for an account | |
| `AccountMadeAdministrator` | The command line made the account an administrator | |
| `AccountLoginLinked`, `AccountLoginUnlinked` | A login at Microsoft, Google or Okta was linked to the account, or removed. A new password by email can remove it too, and then nobody is named as the actor | `Provider`: `microsoft`, `google` or `okta` |
| `AccountChanged` | Something else happened to the account | `Event` names it |
| `AuditExported` | Somebody downloaded the audit | The filters. Of a search only that there was one, because people search for names |

A sign-in that works has no entry. `GET api/administration/audit/kinds` has all kinds, also those that belong to other pages
of the administration.

## Read it

All below `api/administration/audit`, for signed-in users with `AuditReader`:

| Request | Answer |
|---|---|
| `GET` | A page of entries, the newest first |
| `GET /{id}` | One entry, with `server`, `requestId` and `changes` |
| `GET /kinds` | The names of all kinds, those of the application last. Your pages have the words for them |
| `GET /export/xlsx` | An Excel file with the same filters |
| `GET /export/csv` | A CSV file with the same filters. `separator` is `comma` (the default), `semicolon` or `tab` |

| Filter | Finds |
|---|---|
| `search` | A part of the user name of who did it or whom it is about, of the name of a service, or of the target. Upper case does not count |
| `kinds` | One of these kinds: `kinds=OrderPaid&kinds=PriceChanged` |
| `actorId`, `accountId` | What this account did, and what was done to it |
| `from`, `to` | From this moment, and before that one. With an offset, `2026-05-01T00:00:00+02:00`, or in UTC. In an address, `+` is written `%2B` |
| `orderByAsc` | `true` for the oldest first |
| `offset`, `count` | The page: `count` is 1 to 200, and 50 without it |

```json
{
  "id": "019b6c7e-4f0a-7c1e-9b1d-2f6a3c5d7e90",
  "at": "2026-05-01T12:00:00Z",
  "kind": "PriceChanged",
  "actorId": "5f0c6d52-8a34-4a53-9a55-0f3f7d2c1b11",
  "actorName": "ada",
  "accountId": null,
  "accountName": null,
  "target": "Product 7",
  "server": "web-1",
  "requestId": "0HNB2V5QK3M7A:00000003",
  "changes": [ { "field": "Price", "old": 1200, "new": 1500 } ]
}
```

- `actorName` with `actorId` is the user name of an account, without it the name of a service. A user can have the name of a
  service, so a page shows the two differently. With an id and no name, the account was deleted.
- A change without `old` and `new` says only that the field changed. `"cut": true` means that the values were too long all
  together.
- `requestId` is in every line that the request wrote into the log.

## Settings

| Setting | Type | Default | Description |
|---|---|---|---|
| `Administration:Audit:KeepFor` | Time | `365.00:00:00` | How long an entry is kept: 30 days to 10 years. Administrators change it on the [app configuration page](administration-app-configuration.md) |
| `Administration:ServerName` | Text | the name of the computer | The name of this server in its entries. Needs a restart |

As an environment variable: `Administration__Audit__KeepFor=730.00:00:00`.

The job `Administration clean-up` deletes what is older, at the start of the application and then once a day, on every node. It also deletes old
[errors of the API](administration-api-errors.md) and old [log files](administration-log-files.md#settings) of servers that are gone. When a
part fails, the others are done all the same, and the log has the reason. It has settings of its own, which need no restart:

| Setting | Type | Default | Description |
|---|---|---|---|
| `Administration:CleanUp:Enabled` | Yes or no | `true` | `false`: nothing is deleted, and the tables grow for ever |
| `Administration:CleanUp:IntervalSettings` | Block | at the start, then daily | When it runs, for example only at night with `FirstRunAt`: see [scheduled jobs](jobs.md) |

## Check that it works

1. Start the application and sign in as an administrator.
2. Open `/api/administration/audit` in the same browser. The first entry is `ApplicationStarted`, with the name of the server
   in its details.
3. Change something that writes an entry, and load the page again.
4. Open `/api/administration/audit/export/xlsx`. The browser saves `audit-<date>-<time>.xlsx`, which opens in Excel or LibreOffice.

| Problem | Reason |
|---|---|
| The answer is 403 | The account has no `AuditReader` |
| The start stops with "The administration needs the accounts" | `AddAdministration` comes before `AddAccounts` |
| `IAuditService.Add` throws "The audit does not know the kind" | The enum is not registered with `AddAuditKinds<T>()` |
| The log warns "The audit has no entry ApplicationStarted of this server" | The database was away, or the migration with `AuditEntries` is missing |
| A spreadsheet puts a CSV file into one column | It expects another separator: `?separator=semicolon`. An Excel file has no separator |
| The Excel file is refused with 400, "An Excel file has room for 1,000,000 rows" | The filters leave more entries. Give `from` and `to`, or take the CSV file |

## In detail

- **In multi-node installations**, all nodes write into the same table, and each entry has the name of its server. Two servers that see the same
  blocked account at the same moment can write two entries.
- **When the database is away**, a change fails together with its entry. The entries for started, stopped and a blocked
  sign-in are written on their own: a failure is a warning in the log, and the server waits 5 seconds for them at most.
- **Names.** An entry has the ids of accounts and never a name. The lists and the file read the user names when somebody
  looks, so they are those of today, and a deleted account leaves none behind.
- **Lengths.** A target is cut after 200 characters and a value after 500. When all changes of an entry have more than 8,000
  characters, only the names of the fields stay.
- **Nobody changes the audit** through an endpoint: there is none for it. Somebody who can write into the database can.
- **The export** is written down before the first line is sent, and without that entry there is no file. It sends the rows
  while it reads them, so a large audit needs little memory. When the context uses a retrying execution strategy
  (`EnableRetryOnFailure`), EF Core reads all rows first: give `from` and `to` then. A download that breaks off is an error in
  the browser, never a shorter file.
- **Formulas.** A value that a spreadsheet would calculate, such as a user name that begins with `=`, gets an apostrophe in
  front in a CSV file. In an Excel file it stays as it is, because its cell is a text and has the format "Text".
- **The Excel file** has one sheet, `Audit`. The times are dates of Excel in UTC, as the name of the column says, because Excel knows
  no time zones. A text with more than 32,767 characters, the limit of a cell, is cut and says so at its end. Control characters
  are left out. The entries are counted before the export, and more than 1,000,000 are refused: a sheet has 1,048,576 rows.
- **The license.** [LargeXlsx](https://github.com/salvois/LargeXlsx) writes the Excel files. It is free for commercial use too, under
  the BSD 2-Clause License: who passes on an application with it adds the copyright notice from its `LICENSE.txt`.
- **Other sites** cannot start an export with a link, because it would write an entry in the name of an administrator. A
  frontend with an address of its own fetches the file with a script, and is in `HttpSettings:Cors:AllowOrigins`.
- **A search** looks at every entry that the other filters leave. With millions of entries, give `from` and `to` as well.
- **Accents.** A letter such as `É` is always found as it was typed. Whether a search for `é` finds it too depends on the
  database and its collation; SQLite does not.
