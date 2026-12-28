namespace CommonLibraries.Administration.Models.LogFiles;

/// <summary>Why a server writes no log files.</summary>
internal enum LogFilesOff
{
    /// <summary><c>Serilog:WriteTo</c> has no entry <c>File</c> with a path.</summary>
    NotConfigured,

    /// <summary>The application does not call <c>ConfigureStandardLogging</c>.</summary>
    NoStandardLogging,

    /// <summary>The folder cannot be written.</summary>
    CannotWrite
}
