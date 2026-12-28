namespace CommonLibraries.Accounts.Settings;

/// <summary>
/// How many attempts are accepted within <see cref="Window"/>. Each number is at least 1. A client is an address, for IPv6 its
/// /48 network.
/// </summary>
internal class LimitSettings
{
    /// <summary>The time in which attempts are counted, and so the longest wait; 15 minutes by default, longer than zero.</summary>
    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Wrong passwords for one local name from one client; 5.</summary>
    public int LocalMaxFailures { get; set; } = 5;

    /// <summary>Wrong passwords for one name of the directory from one client; 3.</summary>
    public int DirectoryMaxFailures { get; set; } = 3;

    /// <summary>
    /// Wrong passwords for one name of the directory from all clients together; 4. Keep it below the limit of the directory,
    /// which would lock the user everywhere.
    /// </summary>
    public int DirectoryMaxFailuresFromAllClients { get; set; } = 4;

    /// <summary>Wrong passwords from one client for all names together; 100.</summary>
    public int MaxFailuresPerClient { get; set; } = 100;

    /// <summary>Registrations, password resets and confirmations from one client; 20.</summary>
    public int MaxRequestsPerClient { get; set; } = 20;
}
