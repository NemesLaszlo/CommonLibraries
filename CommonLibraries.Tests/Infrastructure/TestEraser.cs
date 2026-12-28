using CommonLibraries.Accounts.Services.Accounts;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>Deletes the posts of an account with all comments, and lets its orders stay without it.</summary>
public class TestEraser(AccountsTestDbContext db, EraserPlan plan) : IAccountDataEraser
{
    public async Task EraseRowsAsync(Guid accountId, CancellationToken cancelToken)
    {
        plan.Calls++;
        if (!plan.Forgets.Contains(nameof(db.ShopOrders)))
        {
            foreach (var order in await db.ShopOrders.Where(o => o.AccountId == accountId).ToArrayAsync(cancelToken))
                order.AccountId = null;
            // When the rest fails, the context still has the orders without their account, and the database has not.
            await db.SaveChangesAsync(cancelToken);
        }
        if (plan.TimesWithNewComment < plan.Calls)
            await db.PostComments.Where(c => db.Posts.Any(p => p.Id == c.PostId && p.AuthorId == accountId)).ExecuteDeleteAsync(cancelToken);
        if (!plan.Forgets.Contains(nameof(db.Posts)))
            db.Posts.RemoveRange(await db.Posts.Where(p => p.AuthorId == accountId).ToArrayAsync(cancelToken));
        if (plan.AtTheEnd is { } once)
        {
            plan.AtTheEnd = null;
            await once();
        }
        // The posts are not saved here: the library does that.
    }

    public Task EraseFilesAsync(Guid accountId, CancellationToken cancelToken) => plan.Files?.Invoke(accountId) ?? Task.CompletedTask;
}
