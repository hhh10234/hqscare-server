using System.Security.Cryptography;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace HQSCare.Api.Extensions;

public sealed class MultipartEnvelopeTooLargeException()
    : IOException("The multipart upload request exceeds the 12 MiB maximum allowed size.");

public static class MultipartRequestExtensions
{
    public const long MaxEnvelopeBytes = 12L * 1024 * 1024;
    private const long MaxPhotoPayloadBytes = 10L * 1024 * 1024;
    private const int BoundaryLengthLimit = 70;

    public static Result<IPhotoUploadStreamSource> CreatePhotoMultipartStreamSource(this HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.ContentType) ||
            !MediaTypeHeaderValue.TryParse(request.ContentType, out var mediaType) ||
            !mediaType.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure<IPhotoUploadStreamSource>(CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection);
        }

        var boundary = HeaderUtilities.RemoveQuotes(mediaType.Boundary).Value;
        if (string.IsNullOrWhiteSpace(boundary) || boundary.Length > BoundaryLengthLimit)
        {
            return Result.Failure<IPhotoUploadStreamSource>(CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection);
        }

        var countingStream = new EnvelopeCountingStream(request.Body, MaxEnvelopeBytes);
        var reader = new MultipartReader(boundary, countingStream)
        {
            BodyLengthLimit = MaxEnvelopeBytes
        };

        return Result.Success<IPhotoUploadStreamSource>(new MultipartPhotoUploadStreamSource(reader));
    }

    private sealed class MultipartPhotoUploadStreamSource(MultipartReader reader) : IPhotoUploadStreamSource
    {
        private MultipartSection? _section;
        private string _fileName = "photo.bin";
        private string _contentType = "application/octet-stream";
        private byte[]? _prefetchedPrefix;
        private bool _sectionOpened;
        private bool _buffered;

        public async Task<Result<byte[]>> ReadPrefixAsync(int maxBytes, CancellationToken ct = default)
        {
            if (maxBytes <= 0)
            {
                return Result.Success<byte[]>([]);
            }

            if (_prefetchedPrefix is not null)
            {
                return Result.Success(_prefetchedPrefix);
            }

            var initResult = await EnsurePrimarySectionAsync(ct);
            if (initResult.IsFailure)
            {
                return Result.Failure<byte[]>(initResult.Error);
            }

            var sectionBody = _section!.Body;
            var buffer = new byte[maxBytes];
            var totalRead = 0;

            try
            {
                while (totalRead < maxBytes)
                {
                    var read = await sectionBody.ReadAsync(buffer.AsMemory(totalRead, maxBytes - totalRead), ct);
                    if (read == 0)
                    {
                        break;
                    }

                    totalRead += read;
                }
            }
            catch (InvalidDataException)
            {
                return Result.Failure<byte[]>(CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection);
            }

            _prefetchedPrefix = buffer.AsSpan(0, totalRead).ToArray();
            return Result.Success(_prefetchedPrefix);
        }

        public async Task<Result<BufferedPhotoStream>> BufferAndHashAsync(CancellationToken ct = default)
        {
            if (_buffered)
            {
                return Result.Failure<BufferedPhotoStream>(CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection);
            }

            _buffered = true;

            var initResult = await EnsurePrimarySectionAsync(ct);
            if (initResult.IsFailure)
            {
                return Result.Failure<BufferedPhotoStream>(initResult.Error);
            }

            var ms = new MemoryStream();
            var ownershipTransferred = false;

            try
            {
                using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                long fileSize = 0;

                if (_prefetchedPrefix is { Length: > 0 })
                {
                    ms.Write(_prefetchedPrefix);
                    sha256.AppendData(_prefetchedPrefix);
                    fileSize += _prefetchedPrefix.Length;
                }

                var sectionBody = _section!.Body;
                var buffer = new byte[8192];
                int read;
                while ((read = await sectionBody.ReadAsync(buffer.AsMemory(), ct)) > 0)
                {
                    fileSize += read;
                    if (fileSize <= MaxPhotoPayloadBytes)
                    {
                        ms.Write(buffer.AsSpan(0, read));
                        sha256.AppendData(buffer.AsSpan(0, read));
                    }
                }

                // Ensure no trailing unexpected multipart sections follow the 'file' section.
                var extraSection = await reader.ReadNextSectionAsync(ct);
                if (extraSection is not null)
                {
                    return Result.Failure<BufferedPhotoStream>(CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection);
                }

                if (fileSize > MaxPhotoPayloadBytes)
                {
                    return Result.Failure<BufferedPhotoStream>(CareTaskErrors.PhotoAttachment.InvalidBinaryFormat);
                }

                ms.Position = 0;
                var sha256Hex = Convert.ToHexStringLower(sha256.GetHashAndReset());
                var result = new BufferedPhotoStream(ms, fileSize, sha256Hex, _fileName, _contentType);
                ownershipTransferred = true;
                return Result.Success(result);
            }
            catch (InvalidDataException)
            {
                return Result.Failure<BufferedPhotoStream>(CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection);
            }
            finally
            {
                if (!ownershipTransferred)
                {
                    await ms.DisposeAsync();
                }
            }
        }

        private async Task<Result> EnsurePrimarySectionAsync(CancellationToken ct)
        {
            if (_sectionOpened)
            {
                return _section is not null
                    ? Result.Success()
                    : Result.Failure(CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection);
            }

            _sectionOpened = true;
            MultipartSection? section;
            try
            {
                section = await reader.ReadNextSectionAsync(ct);
            }
            catch (InvalidDataException)
            {
                return Result.Failure(CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection);
            }

            if (section is null ||
                !ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var contentDisposition) ||
                !contentDisposition.DispositionType.Equals("form-data", StringComparison.OrdinalIgnoreCase))
            {
                return Result.Failure(CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection);
            }

            var fieldName = HeaderUtilities.RemoveQuotes(contentDisposition.Name).Value;
            var fileNameStar = HeaderUtilities.RemoveQuotes(contentDisposition.FileNameStar).Value;
            var fileNameRaw = HeaderUtilities.RemoveQuotes(contentDisposition.FileName).Value;
            var resolvedFileName = !string.IsNullOrWhiteSpace(fileNameStar) ? fileNameStar : fileNameRaw;

            if (!string.Equals(fieldName, "file", StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(resolvedFileName))
            {
                return Result.Failure(CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection);
            }

            _section = section;
            _fileName = resolvedFileName;
            _contentType = !string.IsNullOrWhiteSpace(section.ContentType) &&
                           MediaTypeHeaderValue.TryParse(section.ContentType, out var partMediaType) &&
                           partMediaType.MediaType.HasValue
                ? partMediaType.MediaType.Value!
                : "application/octet-stream";

            return Result.Success();
        }
    }

    private sealed class EnvelopeCountingStream(Stream inner, long maxBytes) : Stream
    {
        private long _bytesRead;

        public override bool CanRead => inner.CanRead;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => _bytesRead;
            set => throw new NotSupportedException();
        }

        public override void Flush() => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = inner.Read(buffer, offset, count);
            CountRead(read);
            return read;
        }

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            var read = await inner.ReadAsync(buffer.AsMemory(offset, count), cancellationToken);
            CountRead(read);
            return read;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await inner.ReadAsync(buffer, cancellationToken);
            CountRead(read);
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private void CountRead(int read)
        {
            if (read > 0 && Interlocked.Add(ref _bytesRead, read) > maxBytes)
            {
                throw new MultipartEnvelopeTooLargeException();
            }
        }
    }
}
