namespace CommonLibraries.Administration.Services.CleanUp;

/// <summary>Deletes what the administration has kept long enough.</summary>
internal interface ICleanUpService
{
    /// <summary>
    /// Deletes entries of the audit and errors of the API after their <c>KeepFor</c>, and what servers that are gone left among the log
    /// files. All of it goes by time alone, so all nodes may do it at once.
    /// </summary>
    /// <exception cref="AggregateException">A part failed. The others were done all the same.</exception>
    Task RunAsync(CancellationToken cancelToken);
}
