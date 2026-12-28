namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>
/// Gives a connection a moment for itself while it switches encryption on and signs in. The LDAP library of Windows mixes up
/// connections that are open at the same time: StartTLS breaks all others in the process with "not enough memory", and a login
/// fails now and then with "a local error occurred" while another connection waits for a slow answer (3 of 1500, measured on
/// Windows 11). libldap does not have these problems, so nothing waits on Linux.
/// </summary>
internal static class WindowsLdapLock
{
    private static readonly ReaderWriterLockSlim Lock = new();

    /// <summary>Switches encryption on and signs in.</summary>
    public static T Alone<T>(Func<T> work)
    {
        if (!OperatingSystem.IsWindows())
            return work();
        Lock.EnterWriteLock();
        try
        {
            return work();
        }
        finally
        {
            Lock.ExitWriteLock();
        }
    }

    /// <summary>Does anything else with a connection.</summary>
    public static T Together<T>(Func<T> work)
    {
        if (!OperatingSystem.IsWindows())
            return work();
        Lock.EnterReadLock();
        try
        {
            return work();
        }
        finally
        {
            Lock.ExitReadLock();
        }
    }
}
