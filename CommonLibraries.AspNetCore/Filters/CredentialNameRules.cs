using System.Text.RegularExpressions;

namespace CommonLibraries.AspNetCore.Filters;

/// <summary>
/// The naming rule shared by the log redactors. It rather hides a harmless value too many than a credential too few.
/// </summary>
internal static partial class CredentialNameRules
{
    /// <summary>True when a header or query parameter of this name holds a credential.</summary>
    public static bool IsCredential(string name) =>
        name.Equals("state", StringComparison.OrdinalIgnoreCase) || AnywhereInName().IsMatch(name) || WordOfName().IsMatch(name);

    // Catches custom names (X-Api-Key, X-Session-Id, access_token, X-Amz-Signature, ...) without listing each one.
    [GeneratedRegex("token|secret|auth|key|password|passwd|passcode|passphrase|pwd|session|sessid|cookie|jwt|saml|assertion|signature|credential",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AnywhereInName();

    // Too short to look for inside other words: "pass" is in "passenger". Words end at a separator or at a capital letter.
    [GeneratedRegex("(?:^|[^A-Za-z]|(?<=[a-z])(?=[A-Z]))(?i:code|sig|otp|totp|pin|pass|ticket|sid)(?:$|[^a-z])", RegexOptions.CultureInvariant)]
    private static partial Regex WordOfName();
}
