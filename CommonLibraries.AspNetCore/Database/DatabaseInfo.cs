namespace CommonLibraries.AspNetCore.Database;

/// <summary>Which database the application uses, for its log. There is no login in it.</summary>
/// <param name="Type">The engine.</param>
/// <param name="Server">The address of the server, or the file of SQLite.</param>
/// <param name="Name">The name of the database. Empty for SQLite.</param>
public sealed record DatabaseInfo(InternalDbType Type, string Server, string Name);
