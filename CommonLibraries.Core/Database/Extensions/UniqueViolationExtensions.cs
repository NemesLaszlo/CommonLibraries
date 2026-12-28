using System.Data.Common;
using System.Globalization;

namespace CommonLibraries;

/// <summary>Recognizes a row that already exists.</summary>
public static class UniqueViolationExtensions
{
    /// <summary>
    /// True when a primary key or a unique index refused a row, on SQLite, PostgreSQL, SQL Server and MySQL. When two servers add
    /// the same row, this tells the second one that it came too late. Takes the exception of <c>SaveChangesAsync</c> too.
    /// </summary>
    public static bool IsUniqueViolation(this Exception exception) =>
        exception.GetInnerException<DbException>() is { } error && error.GetType().Name switch
        {
            // A primary key and a unique index each have a code.
            "SqliteException" => NumberOf(error, "SqliteExtendedErrorCode") is 1555 or 2067,
            "SqlException" => NumberOf(error, "Number") is 2627 or 2601,
            // ER_DUP_ENTRY and ER_DUP_ENTRY_WITH_KEY_NAME
            "MySqlException" => NumberOf(error, "Number") is 1062 or 1586,
            // The code for it in PostgreSQL.
            _ => error.SqlState == "23505"
        };

    /// <summary>By name, because the application chooses the provider and the library references none.</summary>
    internal static int NumberOf(DbException error, string property) =>
        Convert.ToInt32(error.GetType().GetProperty(property)?.GetValue(error), CultureInfo.InvariantCulture);
}
