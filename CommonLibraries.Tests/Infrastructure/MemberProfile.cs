using CommonLibraries.Accounts.Services.Accounts;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>Complete as soon as there is a row.</summary>
public class MemberProfile(AccountsTestDbContext db) : IAccountProfile<NewMember>
{
    public async Task SaveAsync(Guid accountId, NewMember fields, CancellationToken cancelToken)
    {
        db.Members.Add(new Member { AccountId = accountId, City = fields.City });
        if (fields.City == "Atlantis")
            throw new AppException<TestError>(TestError.InvalidInput, "There is no such city", 400);
        await db.SaveChangesAsync(cancelToken);
    }

    public Task<bool> IsCompleteAsync(Guid accountId, CancellationToken cancelToken) => db.Members.AnyAsync(m => m.AccountId == accountId, cancelToken);
}
