using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace CommonLibraries.Core.Database.MigrationLock;

/// <summary>
/// The lock identity of one migrated database (and schema): stable across nodes and restarts, short enough for every
/// provider (MySQL lock names are limited to 64 characters), and different for two apps in other databases or schemas.
/// </summary>
internal static class MigrationLockName
{
    private const string Prefix = "ef-migrations-";

    public static string For(string? database, string? schema) =>
        Prefix + Convert.ToHexString(hash(database, schema), 0, 12).ToLowerInvariant();

    /// <summary>The same identity as a 64-bit key, for PostgreSQL advisory locks.</summary>
    public static long KeyFor(string? database, string? schema) =>
        BinaryPrimitives.ReadInt64BigEndian(hash(database, schema));

    private static byte[] hash(string? database, string? schema) =>
        SHA256.HashData(Encoding.UTF8.GetBytes($"{database}\n{schema}"));
}
