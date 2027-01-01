using System.Runtime.InteropServices;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>
/// Sets what .NET has no property for in libldap, which it uses everywhere but on Windows. Without the timeouts it waits forever, because
/// that of <c>LdapConnection</c> is for queries only. And the settings of the computer could switch the check of certificates off.
/// </summary>
internal static class OpenLdapLibrary
{
    // From ldap.h.
    private const int Timeout = 0x5002;
    private const int NetworkTimeout = 0x5005;
    private const int RequireCertificate = 0x6006;
    private const int Demand = 2;

    // The names that .NET tries. The first comes with the newer packages, the others name a version.
    private static readonly string[] Names = ["libldap.so.2", "libldap-2.6.so.0", "libldap-2.5.so.0", "libldap-2.4.so.2", "libldap.dylib"];

    private static readonly Lazy<nint> SetOption = new(load);

    /// <summary>
    /// The options of all connections that are made from now on. A connection copies them when it is made, so make it under
    /// the same lock.
    /// </summary>
    public static void SetOptions(TimeSpan timeout)
    {
        var setTime = Marshal.GetDelegateForFunctionPointer<SetTime>(SetOption.Value);
        var time = new Time { Seconds = (nint)timeout.TotalSeconds };
        foreach (var option in new[] { Timeout, NetworkTimeout })
            if (setTime(IntPtr.Zero, option, in time) != 0)
                throw new DirectoryFailureException("The library libldap does not accept a timeout.");

        // The variable LDAPTLS_REQCERT or the file ldap.conf can say "never", and then anybody on the way could read the passwords.
        var setNumber = Marshal.GetDelegateForFunctionPointer<SetNumber>(SetOption.Value);
        if (setNumber(IntPtr.Zero, RequireCertificate, Demand) != 0)
            throw new DirectoryFailureException("The library libldap does not accept that certificates have to be checked.");
    }

    private static nint load()
    {
        foreach (var name in Names)
            if (NativeLibrary.TryLoad(name, out var library))
                return NativeLibrary.GetExport(library, "ldap_set_option");
        throw new DirectoryFailureException("LoginSettings:Directory needs the library libldap, which is not installed. Its package is libldap2 or " +
            "libldap-2.5-0 on Debian and Ubuntu, libldap on Alpine, openldap on Red Hat and Fedora, and libldap2 or libldap-2 on openSUSE.",
            settingsAreWrong: true);
    }

    private delegate int SetTime(IntPtr connection, int option, in Time value);

    private delegate int SetNumber(IntPtr connection, int option, in int value);

    /// <summary>The <c>timeval</c> of C.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Time
    {
        public nint Seconds;
        public nint Microseconds;
    }
}
