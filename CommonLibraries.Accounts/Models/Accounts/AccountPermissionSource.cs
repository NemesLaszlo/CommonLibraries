namespace CommonLibraries.Accounts.Models.Accounts;

/// <summary>Who gave a permission. The numbers are stored.</summary>
public enum AccountPermissionSource
{
    /// <summary>An administrator. A login does not change it.</summary>
    Administrator = 0,

    /// <summary>The settings.</summary>
    Settings = 1,

    /// <summary>A group of the directory.</summary>
    Directory = 2
}
