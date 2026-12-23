# Queries and DTOs

## One page of a query

`PerformQuery` counts all rows, orders them, reads one page and converts it:

```csharp
using CommonLibraries;
using CommonLibraries.Core.Pagination;

public enum BookOrder { Title, Author, Year }

[HttpGet]
public Task<PaginationDTO<BookDTO>> Get([FromQuery] SimpleQueryInputDTO<BookOrder> query, CancellationToken cancelToken) =>
    db.Books.Where(b => b.Year > 1900)
        .PerformQuery(query, books => books.Select(b => b.Convert<BookDTO>()), cancelToken, tieBreaker: nameof(Book.Id));
```

`GET /books?orderBy=Year&orderByAsc=false&offset=20&count=10` answers:

```json
{ "offset": 20, "count": 10, "totalItemCount": 111, "items": [ ... ] }
```

The names of the enum are the properties a caller may order by, so nobody can order by a column you did not list. When a
property has another name in the model, pass a mapping: `new() { ["Writer"] = nameof(Book.AuthorName) }`.

**Name a unique property as the `tieBreaker`.** Many books have the same year, and a database may return them in another
order each time. Without a second order, a book can then be on two pages, and another one on none.

A negative offset or count is invalid input for the DTOs below, and an exception in your own code.

| Input | For |
|---|---|
| `PaginationInputDTO` | A page without an order. Order the query yourself, or pages may overlap |
| `SimpleQueryInputDTO<TEnum>` | A page ordered by one property; fits a query string |
| `QueryInput<TEnum>` | A page ordered by several properties; fits a request body |

Without `count`, everything after the offset is returned. For a large table, set a limit yourself:

```csharp
query.Count = Math.Clamp(query.Count ?? 50, 1, 200);
```

`PerformQueryNonAsync` does the same for a list in memory: `list.AsQueryable().PerformQueryNonAsync(...)`.

## Queries put together at run time

```csharp
// Books that contain any of the words; there must be at least one
var conditions = words.Select(word => (Expression<Func<Book, bool>>)(b => b.Title.Contains(word))).ToArray();
books = books.WhereOr(conditions);

// Order by a property known by its name
books = books.OrderBy("Year", desc: true, isThenBy: false).OrderBy("Title", desc: false, isThenBy: true);
```

## Copying between models and DTOs

Mark both classes with `IDomainClass`, which has no members:

```csharp
var dto = book.Convert<BookDTO>();                           // a new object
book.CopyPropertiesFrom(dto, nameof(Book.Id));               // into an existing one, without the id
```

A property is copied when both classes have it with the same name and exactly the same type, readable and writable from
outside. Others keep their value without a warning: an `int` is not copied to an `int?`. Objects and lists are not cloned,
both sides then point to the same one. `Convert` of null returns an empty object, so check first whether there is a book.

`UnsafeConvert`, `UnsafeCopyTo` and `UnsafeCopyFrom` also take a class on the other side that is not marked. When neither
side is, use `DomainClassExtensions.CopyProperties(source, target)`.

## Other extensions

| Method | What it does |
|---|---|
| `text.Encrypt(secret)`, `text.Decrypt(secret)` | AES-256-GCM for short texts, such as a password in a settings table. The secret needs at least 16 random characters, for example from `openssl rand -base64 32` |
| `value.ToJson()`, `json.FromJson<T>()`, `value.ToJsonObject()` | Short forms of `System.Text.Json` |
| `exception.GetInnerException<T>()` | Finds an exception among the inner ones |
| `value.GetAttribute<T>()` | Reads an attribute of an enum value |
| `dictionary.GetOrCreate(key)` | Gets a value, or stores a new one |
| `SizeHelper.GetSize("20mb")` | Reads a size as bytes (`CommonLibraries.Core.Helpers`) |
