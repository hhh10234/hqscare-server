using System.Text.Encodings.Web;
using System.Text.Json;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Api.Serialization;

internal sealed class ZoneMapPayloadBudgetGuard(IOptions<JsonOptions> jsonOptions) : IZoneMapPayloadBudgetGuard
{
    private readonly JsonSerializerOptions _serializerOptions = CreateEffectiveOptions(jsonOptions);

    public Result EnsureWithinBudget(ZoneMapListResponse payload, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ct.ThrowIfCancellationRequested();

        using var stream = new BoundedByteCountingStream(ZoneMapReadPolicy.MaxUtf8ResponseBytes, ct);
        try
        {
            JsonSerializer.Serialize(stream, payload, _serializerOptions);
            return Result.Success();
        }
        catch (PayloadBudgetExceededException)
        {
            return Result.Failure(ZoneErrors.MapReadLimitExceeded);
        }
    }

    private static JsonSerializerOptions CreateEffectiveOptions(IOptions<JsonOptions> jsonOptions)
    {
        ArgumentNullException.ThrowIfNull(jsonOptions);
        var source = jsonOptions.Value.JsonSerializerOptions;
        return new JsonSerializerOptions(source)
        {
            Encoder = source.Encoder ?? JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
    }

    private sealed class PayloadBudgetExceededException : Exception;

    private sealed class BoundedByteCountingStream(long maxBytes, CancellationToken ct) : Stream
    {
        private long _totalBytes;

        public int WriteCallCount { get; private set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => _totalBytes;

        public override long Position
        {
            get => _totalBytes;
            set => throw new NotSupportedException();
        }

        public override void Flush() => ct.ThrowIfCancellationRequested();

        public override Task FlushAsync(CancellationToken cancellationToken)
        {
            ct.ThrowIfCancellationRequested();
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            ArgumentNullException.ThrowIfNull(buffer);
            ArgumentOutOfRangeException.ThrowIfNegative(offset);
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            if (buffer.Length - offset < count)
            {
                throw new ArgumentException("Offset and length were out of bounds for the array.");
            }

            CountBytes(count);
        }

        public override void Write(ReadOnlySpan<byte> buffer) =>
            CountBytes(buffer.Length);

        public override void WriteByte(byte value) =>
            CountBytes(1);

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) =>
            throw new NotSupportedException();

        private void CountBytes(int count)
        {
            ct.ThrowIfCancellationRequested();
            WriteCallCount++;
            checked
            {
                _totalBytes += count;
            }

            if (_totalBytes > maxBytes)
            {
                throw new PayloadBudgetExceededException();
            }
        }
    }
}
