namespace CommonLibraries.AspNetCore.Database;

/// <summary>The database that the section <c>ConnectionStrings</c> names.</summary>
/// <param name="Type">The engine.</param>
/// <param name="ConnectionString">Where it is, and the login.</param>
/// <param name="Schema">The schema of the tables, or null for the default one.</param>
/// <param name="MySqlServerVersion">The version of the MySQL server, or null when the settings do not name it.</param>
public sealed record DatabaseConnection(InternalDbType Type, string ConnectionString, string? Schema = null, string? MySqlServerVersion = null)
{
    /// <summary>Only the engine. The connection string can have a password, which must not reach a log.</summary>
    public override string ToString() => Type.ToString();
}
