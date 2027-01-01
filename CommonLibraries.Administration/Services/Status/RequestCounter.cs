namespace CommonLibraries.Administration.Services.Status;

/// <summary>Counts the requests to this server since its start.</summary>
internal sealed class RequestCounter
{
    private long _total;

    public long Total => Interlocked.Read(ref _total);

    public void Add() => Interlocked.Increment(ref _total);
}
