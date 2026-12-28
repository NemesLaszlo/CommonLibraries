using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.Local;

/// <summary>Hashes and checks passwords, in the format of ASP.NET Core Identity.</summary>
internal static class Passwords
{
    public const int MinLength = 10;

    public const int MaxLength = 200;

    // As OWASP recommends for this hash (PBKDF2 with HMAC-SHA512); the default of ASP.NET Core is lower. The number is part of
    // each hash, so it can be raised: old hashes still work, and the next sign-in replaces them.
    private const int Iterations = 220_000;

    private static readonly PasswordHasher<object> hasher = new(Options.Create(new PasswordHasherOptions { IterationCount = Iterations }));
    private static readonly object nobody = new();
    private static readonly string hashOfNobody = Hash(Guid.NewGuid().ToString());

    public static string Hash(string password) => hasher.HashPassword(nobody, password);

    /// <summary>Checks a password. Without a hash it takes as long as with one, so the time does not tell whether there is an account.</summary>
    /// <param name="hash">The hash, or null when there is none.</param>
    /// <param name="password">What was entered.</param>
    /// <param name="isOutdated">True when the password is right and needs a new hash.</param>
    public static bool IsRight(string? hash, string password, out bool isOutdated)
    {
        var result = hasher.VerifyHashedPassword(nobody, hash ?? hashOfNobody, password);
        isOutdated = hash != null && result == PasswordVerificationResult.SuccessRehashNeeded;
        return hash != null && result != PasswordVerificationResult.Failed;
    }
}
