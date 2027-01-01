namespace CommonLibraries.Administration.Services.Export;

/// <summary>
/// Writes into the body of a response for a library that also writes synchronously, which the web server refuses. What comes waits in
/// memory and is sent with the next asynchronous write, as soon as there is enough of it. The end needs a <see cref="FlushAsync"/>.
/// </summary>
internal sealed class AsyncOutput(Stream body, CancellationToken cancelToken) : Stream
{
    private const int EnoughToSend = 16 * 1024;

    private readonly MemoryStream _waiting = new();

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override void Write(byte[] buffer, int offset, int count) => _waiting.Write(buffer, offset, count);

    public override void Write(ReadOnlySpan<byte> buffer) => _waiting.Write(buffer);

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        _waiting.Write(buffer.Span);
        if (_waiting.Length >= EnoughToSend)
            await FlushAsync(cancellationToken);
    }

    public override void Flush()
    {
        // Nothing can be sent here. It waits for the next asynchronous write.
    }

    /// <summary>Sends what waits. The library passes no token on, so that of the request counts.</summary>
    public override async Task FlushAsync(CancellationToken cancellationToken)
    {
        await body.WriteAsync(_waiting.GetBuffer().AsMemory(0, (int)_waiting.Length), cancelToken);
        _waiting.SetLength(0);
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();
}
