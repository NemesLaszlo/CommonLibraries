using CommonLibraries.Tests.Administration.LogFiles;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>For a test that needs a second process: it starts this assembly as a program.</summary>
internal static class Program
{
    public static Task Main(string[] args) => LogFileProcess.WriteAsync(args[0], args[1], int.Parse(args[2]));
}
