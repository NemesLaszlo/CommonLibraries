namespace CommonLibraries.Administration.Models.LogFiles;

/// <summary>Why a server writes no log files.</summary>
internal enum LogFilesOff
{
    /// <summary>The application gave no folder.</summary>
    NoFolder,

    /// <summary>The setting <c>LogFiles:Enabled</c> is false.</summary>
    SwitchedOff,

    /// <summary>The application does not call <c>ConfigureStandardLogging</c>.</summary>
    NoStandardLogging,

    /// <summary>The folder cannot be written.</summary>
    CannotWrite
}
