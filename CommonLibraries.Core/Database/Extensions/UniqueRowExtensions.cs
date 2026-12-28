namespace CommonLibraries;

/// <summary>Saves rows of which there can be only one, such as a brand with a name or the basket of an account.</summary>
public static class UniqueRowExtensions
{
    private const int MostTries = 5;

    /// <summary>
    /// Saves the changes of the context, unless a primary key or a unique index refuses one of them, because somebody else has the value
    /// already. Call it outside a transaction: after a refused row, PostgreSQL takes no other statement in the same one.
    /// </summary>
    /// <returns>
    /// False when somebody else has the value. The context still has the change then: detach it before you save something else.
    /// </returns>
    public static async Task<bool> TrySaveUniqueAsync(this IDbContext db, CancellationToken cancelToken = default)
    {
        for (var tries = 1; tries < MostTries; tries++)
        {
            try
            {
                return await trySaveAsync(db, cancelToken);
            }
            catch (Exception ex) when (ex.IsDeadlock())
            {
                // When two requests wait for a third one that is rolled back, MySQL ends one of the two, although no row is there yet.
            }
        }
        return await trySaveAsync(db, cancelToken);
    }

    private static async Task<bool> trySaveAsync(IDbContext db, CancellationToken cancelToken)
    {
        try
        {
            await db.SaveChangesAsync(cancelToken);
            return true;
        }
        catch (Exception ex) when (ex.IsUniqueViolation())
        {
            return false;
        }
    }
}
