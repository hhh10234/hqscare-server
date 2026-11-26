using System.Buffers.Binary;
using System.Text;
using SkiaSharp;

namespace HQSCare.DecoderWorker;

/// <summary>
/// Result of scanning PNG chunk structure for animated chunks (acTL) versus static proof (IDAT).
/// </summary>
public enum PngScanResult
{
    /// <summary>
    /// Encounted acTL chunk before first IDAT chunk; proven animated PNG (APNG).
    /// </summary>
    Animated = 1,

    /// <summary>
    /// Reached first IDAT chunk without encountering any acTL chunk; proven static PNG.
    /// </summary>
    StaticProven = 2,

    /// <summary>
    /// Corrupt structure, premature EOF, IEND before IDAT, negative length, or budget exceeded (> 1000 chunks).
    /// </summary>
    InvalidOrUnproven = 3
}

/// <summary>
/// Result of preflight identification and raster decoding.
/// </summary>
public sealed record DecodeResult(
    bool Success,
    int Width,
    int Height,
    string? MimeType,
    string? ErrorCode)
{
    public static DecodeResult SuccessResult(int width, int height, string mimeType) =>
        new(true, width, height, mimeType, null);

    public static DecodeResult Failure(string errorCode) =>
        new(false, 0, 0, null, errorCode);
}

/// <summary>
/// Image decoder utility executing bounded preflight format/dimension probe and raster load verification.
/// </summary>
public static class ImageDecoder
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>
    /// Scans PNG chunks to determine whether the image is animated (APNG), proven static, or malformed/unproven.
    /// Enforces maximum 1000 chunks budget before first IDAT, checks bit 31 negative length,
    /// and rejects IEND before IDAT.
    /// </summary>
    public static PngScanResult ScanPngChunks(Stream stream)
    {
        var originalPosition = stream.CanSeek ? stream.Position : 0;
        try
        {
            Span<byte> sig = stackalloc byte[8];
            if (ReadExact(stream, sig) < 8)
            {
                return PngScanResult.InvalidOrUnproven;
            }

            if (!sig.SequenceEqual(PngSignature))
            {
                return PngScanResult.InvalidOrUnproven;
            }

            var chunkCount = 0;
            long totalBytesScanned = 8L;
            const long maxByteBudget = 10L * 1024 * 1024; // 10 MiB byte budget

            Span<byte> header = stackalloc byte[8]; // 4 bytes length, 4 bytes type
            while (true)
            {
                var bytesRead = ReadExact(stream, header);
                if (bytesRead < 8)
                {
                    return PngScanResult.InvalidOrUnproven;
                }

                totalBytesScanned += 8L;
                if (totalBytesScanned > maxByteBudget)
                {
                    return PngScanResult.InvalidOrUnproven;
                }

                // Bit 31 set indicates negative/overflow length
                if ((header[0] & 0x80) != 0)
                {
                    return PngScanResult.InvalidOrUnproven;
                }

                var length = BinaryPrimitives.ReadInt32BigEndian(header[..4]);
                if (length < 0)
                {
                    return PngScanResult.InvalidOrUnproven;
                }

                chunkCount++;
                if (chunkCount > 1000)
                {
                    return PngScanResult.InvalidOrUnproven;
                }

                var typeStr = Encoding.ASCII.GetString(header.Slice(4, 4));
                var chunkSkip = (long)length + 4L;

                if (typeStr == "IHDR")
                {
                    totalBytesScanned += chunkSkip;
                    if (totalBytesScanned > maxByteBudget || !SkipBytes(stream, chunkSkip))
                    {
                        return PngScanResult.InvalidOrUnproven;
                    }
                    continue;
                }

                if (typeStr == "acTL")
                {
                    return PngScanResult.Animated;
                }

                if (typeStr == "IDAT")
                {
                    if (stream.CanSeek)
                    {
                        var remainingStreamBytes = stream.Length - stream.Position;
                        if (chunkSkip > remainingStreamBytes)
                        {
                            return PngScanResult.InvalidOrUnproven;
                        }
                    }
                    return PngScanResult.StaticProven;
                }

                if (typeStr == "IEND")
                {
                    return PngScanResult.InvalidOrUnproven;
                }

                // Skip chunk payload + 4 bytes CRC
                totalBytesScanned += chunkSkip;
                if (totalBytesScanned > maxByteBudget || !SkipBytes(stream, chunkSkip))
                {
                    return PngScanResult.InvalidOrUnproven;
                }
            }
        }
        finally
        {
            if (stream.CanSeek)
            {
                stream.Position = originalPosition;
            }
        }
    }

    /// <summary>
    /// Inspects WebP container for VP8X extended header animation flag (bit 1 of flags byte).
    /// </summary>
    public static bool InspectWebP(Stream stream)
    {
        var originalPosition = stream.CanSeek ? stream.Position : 0;
        try
        {
            Span<byte> riffHeader = stackalloc byte[12]; // 4 bytes RIFF, 4 bytes size, 4 bytes WEBP
            if (ReadExact(stream, riffHeader) < 12)
            {
                return false;
            }

            if (Encoding.ASCII.GetString(riffHeader[..4]) != "RIFF" ||
                Encoding.ASCII.GetString(riffHeader.Slice(8, 4)) != "WEBP")
            {
                return false;
            }

            Span<byte> chunkHeader = stackalloc byte[8]; // 4 bytes FourCC, 4 bytes size
            while (true)
            {
                var bytesRead = ReadExact(stream, chunkHeader);
                if (bytesRead < 8)
                {
                    return false;
                }

                var fourCc = Encoding.ASCII.GetString(chunkHeader[..4]);
                var chunkSize = BinaryPrimitives.ReadInt32LittleEndian(chunkHeader.Slice(4, 4));
                if (chunkSize < 0)
                {
                    return false;
                }

                // Chunks in RIFF/WebP are padded to even number of bytes
                var paddedSize = (chunkSize + 1) & ~1;

                if (fourCc == "VP8X")
                {
                    if (chunkSize < 1)
                    {
                        return false;
                    }
                    var flagsByte = stream.ReadByte();
                    if (flagsByte == -1)
                    {
                        return false;
                    }
                    // Bit 1 = Animation
                    return (flagsByte & 0x02) != 0;
                }

                if (!SkipBytes(stream, paddedSize))
                {
                    return false;
                }
            }
        }
        finally
        {
            if (stream.CanSeek)
            {
                stream.Position = originalPosition;
            }
        }
    }

    /// <summary>
    /// Performs preflight format inspection and raster decoding with dimension bounds enforcement.
    /// </summary>
    public static async Task<DecodeResult> DecodeAsync(Stream stream, CancellationToken ct = default)
    {
        var originalPosition = stream.CanSeek ? stream.Position : 0;
        try
        {
            // Step 1: Detect GIF signature
            Span<byte> gifSig = stackalloc byte[6];
            var sigRead = ReadExact(stream, gifSig);
            if (stream.CanSeek)
            {
                stream.Position = originalPosition;
            }

            if (sigRead >= 6)
            {
                var sigStr = Encoding.ASCII.GetString(gifSig);
                if (sigStr == "GIF87a" || sigStr == "GIF89a")
                {
                    return DecodeResult.Failure("CareTask.PhotoAttachment.AnimatedImagesNotAllowed");
                }
            }

            // Step 2: PNG Tri-State Chunk Inspection
            Span<byte> pngSig = stackalloc byte[8];
            var pngRead = ReadExact(stream, pngSig);
            if (stream.CanSeek)
            {
                stream.Position = originalPosition;
            }

            if (pngRead >= 8 && pngSig.SequenceEqual(PngSignature))
            {
                var pngResult = ScanPngChunks(stream);
                if (stream.CanSeek)
                {
                    stream.Position = originalPosition;
                }

                if (pngResult == PngScanResult.Animated)
                {
                    return DecodeResult.Failure("CareTask.PhotoAttachment.AnimatedImagesNotAllowed");
                }
                if (pngResult == PngScanResult.InvalidOrUnproven)
                {
                    return DecodeResult.Failure("CareTask.PhotoAttachment.InvalidImageEnvelope");
                }
            }

            // Step 3: WebP Animation Flag Inspection
            Span<byte> webpSig = stackalloc byte[12];
            var webpRead = ReadExact(stream, webpSig);
            if (stream.CanSeek)
            {
                stream.Position = originalPosition;
            }

            if (webpRead >= 12 &&
                Encoding.ASCII.GetString(webpSig[..4]) == "RIFF" &&
                Encoding.ASCII.GetString(webpSig.Slice(8, 4)) == "WEBP")
            {
                if (InspectWebP(stream))
                {
                    return DecodeResult.Failure("CareTask.PhotoAttachment.AnimatedImagesNotAllowed");
                }
                if (stream.CanSeek)
                {
                    stream.Position = originalPosition;
                }
            }

            // Step 4 & 5: Preflight SKCodec Probe and Raster Decode Verification
            try
            {
                ct.ThrowIfCancellationRequested();

                if (stream.CanSeek)
                {
                    stream.Position = originalPosition;
                }

                using var probeStream = new MemoryStream();
                await stream.CopyToAsync(probeStream, ct);
                probeStream.Position = 0;

                ct.ThrowIfCancellationRequested();

                using var codec = SKCodec.Create(probeStream);
                if (codec is null)
                {
                    return DecodeResult.Failure("CareTask.PhotoAttachment.DecodeFailed");
                }

                if (codec.EncodedFormat == SKEncodedImageFormat.Gif)
                {
                    return DecodeResult.Failure("CareTask.PhotoAttachment.AnimatedImagesNotAllowed");
                }

                var mimeType = codec.EncodedFormat switch
                {
                    SKEncodedImageFormat.Jpeg => "image/jpeg",
                    SKEncodedImageFormat.Png => "image/png",
                    SKEncodedImageFormat.Webp => "image/webp",
                    _ => null
                };

                if (mimeType is null)
                {
                    return DecodeResult.Failure("CareTask.PhotoAttachment.DecodeFailed");
                }

                if (codec.FrameCount > 1)
                {
                    return DecodeResult.Failure("CareTask.PhotoAttachment.AnimatedImagesNotAllowed");
                }

                var info = codec.Info;
                if (info.Width <= 0 || info.Height <= 0)
                {
                    return DecodeResult.Failure("CareTask.PhotoAttachment.DecodeFailed");
                }

                // Enforce dimension bounds (<= 4096 x 4096) before raster allocation
                if (info.Width > 4096 || info.Height > 4096)
                {
                    return DecodeResult.Failure("CareTask.PhotoAttachment.DimensionsExceeded");
                }

                ct.ThrowIfCancellationRequested();

                var targetInfo = new SKImageInfo(
                    info.Width,
                    info.Height,
                    SKColorType.Rgba8888,
                    SKAlphaType.Unpremul);
                using var bitmap = new SKBitmap(targetInfo);
                var decodeResult = codec.GetPixels(bitmap.Info, bitmap.GetPixels());
                if (decodeResult != SKCodecResult.Success)
                {
                    return DecodeResult.Failure("CareTask.PhotoAttachment.DecodeFailed");
                }

                ct.ThrowIfCancellationRequested();

                return DecodeResult.SuccessResult(info.Width, info.Height, mimeType);
            }
            catch (OperationCanceledException)
            {
                return DecodeResult.Failure("CareTask.PhotoAttachment.DecodeTimeout");
            }
            catch
            {
                return DecodeResult.Failure("CareTask.PhotoAttachment.DecodeFailed");
            }
        }
        finally
        {
            if (stream.CanSeek)
            {
                stream.Position = originalPosition;
            }
        }
    }

    private static int ReadExact(Stream stream, Span<byte> buffer)
    {
        var totalRead = 0;
        while (totalRead < buffer.Length)
        {
            var read = stream.Read(buffer[totalRead..]);
            if (read == 0)
            {
                break;
            }
            totalRead += read;
        }
        return totalRead;
    }

    private static bool SkipBytes(Stream stream, long count)
    {
        if (count < 0)
        {
            return false;
        }

        if (stream.CanSeek)
        {
            if (stream.Position + count > stream.Length)
            {
                return false;
            }
            stream.Position += count;
            return true;
        }

        Span<byte> buffer = stackalloc byte[1024];
        var remaining = count;
        while (remaining > 0)
        {
            var toRead = (int)Math.Min(remaining, buffer.Length);
            var read = stream.Read(buffer[..toRead]);
            if (read == 0)
            {
                return false;
            }
            remaining -= read;
        }
        return true;
    }
}
