using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Interfaces;

public interface IPhotoUploadStreamSource
{
    Task<Result<byte[]>> ReadPrefixAsync(int maxBytes, CancellationToken ct = default);

    Task<Result<BufferedPhotoStream>> BufferAndHashAsync(CancellationToken ct = default);
}

public sealed class BufferedPhotoStream(
    MemoryStream content,
    long fileSize,
    string sha256Hex,
    string fileName,
    string contentType) : Stream
{
    public MemoryStream Content { get; } = content ?? throw new ArgumentNullException(nameof(content));

    public long FileSize { get; } = fileSize;

    public string Sha256Hex { get; } = sha256Hex ?? throw new ArgumentNullException(nameof(sha256Hex));

    public string FileName { get; } = fileName ?? throw new ArgumentNullException(nameof(fileName));

    public string ContentType { get; } = contentType ?? throw new ArgumentNullException(nameof(contentType));

    public override bool CanRead => Content.CanRead;

    public override bool CanSeek => Content.CanSeek;

    public override bool CanWrite => Content.CanWrite;

    public override long Length => Content.Length;

    public override long Position
    {
        get => Content.Position;
        set => Content.Position = value;
    }

    public override void Flush() => Content.Flush();

    public override int Read(byte[] buffer, int offset, int count) => Content.Read(buffer, offset, count);

    public override int Read(Span<byte> buffer) => Content.Read(buffer);

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        Content.ReadAsync(buffer, cancellationToken);

    public override long Seek(long offset, SeekOrigin origin) => Content.Seek(offset, origin);

    public override void SetLength(long value) => Content.SetLength(value);

    public override void Write(byte[] buffer, int offset, int count) => Content.Write(buffer, offset, count);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Content.Dispose();
        }

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        await Content.DisposeAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }
}
