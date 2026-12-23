using System.Linq.Expressions;
using BookStore.Database;
using CommonLibraries;
using CommonLibraries.AspNetCore.Services.ViewRender;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookStore.Controllers;

[ApiController]
[Route("api/books")]
public class BooksController(BookStoreDbContext db, IViewRenderService views) : ControllerBase
{
    /// <summary>One page of books: <c>?search=ada&amp;orderBy=Year&amp;orderByAsc=false&amp;offset=0&amp;count=10</c></summary>
    [HttpGet]
    public Task<PaginationDTO<BookDTO>> Get([FromQuery] BookQueryDTO query, CancellationToken cancelToken)
    {
        var books = db.Books.AsNoTracking();
        if (query.Search is { Length: > 0 } words)
            books = books.WhereOr([.. words.Select(word =>
                (Expression<Func<Book, bool>>)(b => b.Title.Contains(word) || b.Author.Contains(word)))]);
        return books.PerformQuery(query, page => page.Select(b => b.Convert<BookDTO>()), cancelToken, tieBreaker: nameof(Book.Id));
    }

    [HttpPost]
    public async Task<BookDTO> Create(CreateBookDTO input, CancellationToken cancelToken)
    {
        if (await db.Books.AnyAsync(b => b.Isbn == input.Isbn, cancelToken))
            throw new AppException<ErrorCode>(ErrorCode.IsbnTaken, "There is a book with this ISBN.", StatusCodes.Status409Conflict);
        var book = input.Convert<Book>();
        db.Books.Add(book);
        await db.SaveChangesAsync(cancelToken);
        return book.Convert<BookDTO>();
    }

    /// <summary>A Razor view as text, as an e-mail would need it.</summary>
    [HttpGet("{id:int}/label")]
    public async Task<ContentResult> GetLabel(int id, CancellationToken cancelToken)
    {
        var book = await db.Books.FindAsync([id], cancelToken)
            ?? throw new AppException<ErrorCode>(ErrorCode.NotFound, "There is no such book.", StatusCodes.Status404NotFound);
        return Content(await views.RenderView("~/Views/Label.cshtml", book.Convert<BookDTO>()), "text/html");
    }
}
