using System.Data.Common;

namespace CommonLibraries;

/// <summary>
/// Recognizes what others can cause who change the same rows at the same moment. The whole transaction can be repeated then. Both know
/// SQLite, PostgreSQL, SQL Server and MySQL, and take the exception of <c>SaveChangesAsync</c> too.
/// </summary>
public static class ConcurrentChangeExtensions
{
    /// <summary>
    /// True when a foreign key refused a change: the row that it needs is gone, or another row still needs the one to delete. SQL Server
    /// has the same number for a check constraint, and SQLite for an error that a trigger raises.
    /// </summary>
    public static bool IsForeignKeyViolation(this Exception exception) =>
        exception.GetInnerException<DbException>() is { } error && error.GetType().Name switch
        {
            // The second one, SQLITE_CONSTRAINT_TRIGGER, comes from a key with ON DELETE RESTRICT.
            "SqliteException" => UniqueViolationExtensions.NumberOf(error, "SqliteExtendedErrorCode") is 787 or 1811,
            "SqlException" => UniqueViolationExtensions.NumberOf(error, "Number") == 547,
            // ER_NO_REFERENCED_ROW and ER_ROW_IS_REFERENCED, each without and with the name of the key
            "MySqlException" => UniqueViolationExtensions.NumberOf(error, "Number") is 1216 or 1217 or 1451 or 1452,
            // foreign_key_violation, and restrict_violation for a key with ON DELETE RESTRICT since PostgreSQL 18
            _ => error.SqlState is "23503" or "23001"
        };

    /// <summary>
    /// True when two transactions waited for each other and the database ended this one. Never on SQLite, where only one writes at a time.
    /// EF Core can put this error into an <see cref="InvalidOperationException"/>.
    /// </summary>
    public static bool IsDeadlock(this Exception exception) =>
        exception.GetInnerException<DbException>() is { } error && error.GetType().Name switch
        {
            "SqliteException" => false,
            "SqlException" => UniqueViolationExtensions.NumberOf(error, "Number") == 1205,
            "MySqlException" => UniqueViolationExtensions.NumberOf(error, "Number") == 1213,
            _ => error.SqlState == "40P01"
        };
}
