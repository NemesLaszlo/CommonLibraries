using System.Runtime.InteropServices;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>
/// Sets the timeouts of libldap, which .NET uses everywhere but on Windows. It waits forever otherwise, and .NET has no property
/// for them (the timeout of <c>LdapConnection</c> is for queries only).
/// </summary>
internal static class OpenLdapLibrary
{
    // From ldap.h.
    private const int Timeout = 0x5002;
    private const int NetworkTimeout = 0x5005;

    // The names that .NET tries. The first comes with the newer packages, the others name a version.
    private static readonly string[] Names = ["libldap.so.2", "libldap-2.6.so.0", "libldap-2.5.so.0", "libldap-2.4.so.2", "libldap.dylib"];

    private static readonly Lazy<SetOption> Set = new(load);

    /// <summary>
    /// The timeouts of all connections that are made from now on. A connection copies them when it is made, so make it under
    /// the same lock.
    /// </summary>
    public static void SetTimeouts(TimeSpan timeout)
    {
        var time = new Time { Seconds = (nint)timeout.TotalSeconds };
        foreach (var option in new[] { Timeout, NetworkTimeout })
            if (Set.Value(IntPtr.Zero, option, in time) != 0)
                throw new DirectoryFailureException("The library libldap does not accept a timeout.");
    }

    private static SetOption load()
    {
        foreach (var name in Names)
            if (NativeLibrary.TryLoad(name, out var library))
                return Marshal.GetDelegateForFunctionPointer<SetOption>(NativeLibrary.GetExport(library, "ldap_set_option"));
        throw new DirectoryFailureException("LoginSettings:Directory needs the library libldap, which is not installed. Its package is libldap2 or " +
            "libldap-2.5-0 on Debian and Ubuntu, libldap on Alpine, openldap on Red Hat and Fedora, and libldap2 or libldap-2 on openSUSE.",
            settingsAreWrong: true);
    }

    private delegate int SetOption(IntPtr connection, int option, in Time value);

    /// <summary>The <c>timeval</c> of C.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Time
    {
        public nint Seconds;
        public nint Microseconds;
    }
}
