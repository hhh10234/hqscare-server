using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using NUnit.Framework;

namespace HQSCare.DecoderWorker.UnitTests;

/// <summary>
/// Pure in-memory unit tests for <see cref="ImageDecoder"/> verifying preflight identification,
/// bounded PNG chunk scanner tri-state, WebP animation inspection, GIF guards, 4096 boundary dimensions,
/// corrupted raster rejection, and shortread/budget envelope fail-closed guards.
/// Mapped to Report-5.1_Unit-Test cases UT-EXV-034..040.
/// </summary>
[TestFixture]
public class ImageDecoderTests
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    #region UT-EXV-034: PNG acTL Chunk Rejection (APNG)

    /// <summary>
    /// UT-EXV-034 (Abnormal): PNG chunk scanner reads stream where acTL chunk appears before IDAT.
    /// Flags image as animated PNG; returns CareTask.PhotoAttachment.AnimatedImagesNotAllowed (400 Bad Request).
    /// SPEC §3.2 PHOTO-03, ERR-12, AC-06.
    /// </summary>
    [Test]
    public void ScanPngChunks_WithAcTLBeforeIDAT_ShouldReturnAnimated()
    {
        // Arrange: valid PNG signature + IHDR + acTL + IDAT + IEND
        var ihdrData = CreateIhdrData(100, 100);
        var actlData = new byte[8]; // 4 bytes num_frames + 4 bytes num_plays
        var idatData = new byte[] { 0x78, 0x9C, 0x63, 0x00, 0x00, 0x00, 0x02, 0x00, 0x01 };

        using var stream = CreatePngStream(
            ("IHDR", ihdrData),
            ("acTL", actlData),
            ("IDAT", idatData),
            ("IEND", []));

        // Act
        var result = ImageDecoder.ScanPngChunks(stream);

        // Assert
        Assert.That(result, Is.EqualTo(PngScanResult.Animated),
            "Presence of acTL chunk before IDAT must be recognized as Animated PNG.");
    }

    #endregion

    #region UT-EXV-035: Static PNG Proof

    /// <summary>
    /// UT-EXV-035 (Normal): PNG chunk scanner reaches IDAT without encountering acTL within budget (1000 chunks).
    /// Confirms static PNG proof (StaticProven); allows progression to worker decode.
    /// SPEC §3.2 PHOTO-03, AC-06.
    /// </summary>
    [Test]
    public void ScanPngChunks_WithIdatAndNoAcTL_ShouldReturnStaticProven()
    {
        // Arrange: valid static PNG: signature + IHDR + IDAT + IEND
        var ihdrData = CreateIhdrData(200, 150);
        var idatData = new byte[] { 0x78, 0x9C, 0x63, 0x00, 0x00, 0x00, 0x02, 0x00, 0x01 };

        using var stream = CreatePngStream(
            ("IHDR", ihdrData),
            ("IDAT", idatData),
            ("IEND", []));

        // Act
        var result = ImageDecoder.ScanPngChunks(stream);

        // Assert
        Assert.That(result, Is.EqualTo(PngScanResult.StaticProven),
            "PNG reaching IDAT without acTL chunk must be proven static.");
    }

    #endregion

    #region UT-EXV-036: WebP & GIF Animation Flag Checks

    /// <summary>
    /// UT-EXV-036 (Abnormal): WebP format inspector encounters VP8X with animation flag bit set.
    /// Returns CareTask.PhotoAttachment.AnimatedImagesNotAllowed (400 Bad Request).
    /// SPEC §3.2 PHOTO-03, ERR-12, AC-06.
    /// </summary>
    [Test]
    public void InspectWebP_WithAnimationFlagSet_ShouldReturnTrueForAnimated()
    {
        // Arrange: WebP with VP8X header and animation bit (bit 1 of flags byte = 0x02)
        using var stream = CreateWebPStream(hasVp8X: true, isAnimated: true);

        // Act
        var isAnimated = ImageDecoder.InspectWebP(stream);

        // Assert
        Assert.That(isAnimated, Is.True,
            "WebP containing VP8X chunk with animation bit set must be detected as animated.");
    }

    /// <summary>
    /// UT-EXV-036 (Normal Variant): WebP with VP8X header without animation flag.
    /// </summary>
    [Test]
    public void InspectWebP_WithoutAnimationFlag_ShouldReturnFalseForStatic()
    {
        // Arrange: WebP with VP8X header without animation flag (flag = 0x00)
        using var stream = CreateWebPStream(hasVp8X: true, isAnimated: false);

        // Act
        var isAnimated = ImageDecoder.InspectWebP(stream);

        // Assert
        Assert.That(isAnimated, Is.False,
            "Static WebP without animation flag must not be flagged as animated.");
    }

    /// <summary>
    /// UT-EXV-036 (GIF Guard): DecodeAsync given animated GIF stream rejects with AnimatedImagesNotAllowed.
    /// </summary>
    [Test]
    public async Task DecodeAsync_WithAnimatedGif_ShouldReturnAnimatedImagesNotAllowed()
    {
        // Arrange: Synthetic GIF89a header with Netscape Application Extension (animation loop)
        using var stream = new MemoryStream();
        stream.Write(Encoding.ASCII.GetBytes("GIF89a"));
        stream.Write([0x20, 0x00, 0x20, 0x00, 0x80, 0x00, 0x00]); // Logical Screen Descriptor
        stream.Write(new byte[6]); // Global Color Table
        // Netscape application block (2.0 loop)
        stream.Write([0x21, 0xFF, 0x0B]);
        stream.Write(Encoding.ASCII.GetBytes("NETSCAPE2.0"));
        stream.Write([0x03, 0x01, 0x00, 0x00, 0x00]);
        stream.WriteByte(0x3B); // Trailer
        stream.Position = 0;

        // Act
        var result = await ImageDecoder.DecodeAsync(stream, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorCode, Is.EqualTo("CareTask.PhotoAttachment.AnimatedImagesNotAllowed"),
                "Animated GIF must be rejected with AnimatedImagesNotAllowed.");
        });
    }

    #endregion

    #region UT-EXV-037: Corrupted Raster Decode Failure (Valid Header, Malformed IDAT)

    /// <summary>
    /// UT-EXV-037 (Abnormal): SkiaSharp unit decoder fixture given stream with 100% valid PNG headers
    /// and correct chunk CRCs, but malformed/corrupted compressed pixel raster payload in IDAT.
    /// Preflight succeeds, but raster decompression fails; returns CareTask.PhotoAttachment.DecodeFailed
    /// (400 Bad Request mapped via Error.Validation per ERR-13, ADR-014, ADR-017).
    /// SPEC §3.2 PHOTO-03, ERR-13, AC-06.
    /// </summary>
    [Test]
    public async Task DecodeAsync_WithCorruptedRasterData_ShouldReturnDecodeFailed()
    {
        // Arrange: 100% valid PNG signature and IHDR with real CRC-32, but invalid deflate raster bytes in IDAT
        var ihdrData = CreateIhdrData(64, 64);
        var garbageIdat = new byte[] { 0x78, 0x9C, 0xDE, 0xAD, 0xBE, 0xEF, 0x00, 0x00, 0x00 };

        using var stream = CreatePngStream(
            ("IHDR", ihdrData),
            ("IDAT", garbageIdat),
            ("IEND", []));

        // Act
        var result = await ImageDecoder.DecodeAsync(stream, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False, "Corrupted raster stream must not succeed decoding.");
            Assert.That(result.ErrorCode, Is.EqualTo("CareTask.PhotoAttachment.DecodeFailed"),
                "Corrupted pixel raster with valid header must fail with canonical CareTask.PhotoAttachment.DecodeFailed.");
        });
    }

    #endregion

    #region UT-EXV-038: Pixel Dimension Ceiling (4096 x 4096) & Boundary Acceptance

    /// <summary>
    /// UT-EXV-038 (Boundary - Over Ceiling Width): Image stream has dimensions Width = 4097, Height = 2000.
    /// Image preflight identification detects dimensions exceeding 4096; rejects with DimensionsExceeded
    /// (400 Bad Request) before full raster allocation/Load.
    /// SPEC §3.2 PHOTO-03, ERR-11, AC-06.
    /// </summary>
    [Test]
    public async Task DecodeAsync_WithWidthExceeding4096_ShouldReturnDimensionsExceeded()
    {
        // Arrange: IHDR declaring Width = 4097, Height = 2000
        var ihdrData = CreateIhdrData(width: 4097, height: 2000);
        using var stream = CreatePngStream(
            ("IHDR", ihdrData),
            ("IDAT", [0x78, 0x9C, 0x63, 0x00, 0x00, 0x00, 0x02, 0x00, 0x01]),
            ("IEND", []));

        // Act
        var result = await ImageDecoder.DecodeAsync(stream, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorCode, Is.EqualTo("CareTask.PhotoAttachment.DimensionsExceeded"),
                "Image with Width = 4097 must be rejected in preflight with DimensionsExceeded.");
        });
    }

    /// <summary>
    /// UT-EXV-038 (Boundary - Over Ceiling Height): Image stream has dimensions Width = 2000, Height = 4097.
    /// Rejects with DimensionsExceeded before full raster allocation/Load.
    /// SPEC §3.2 PHOTO-03, ERR-11, AC-06.
    /// </summary>
    [Test]
    public async Task DecodeAsync_WithHeightExceeding4096_ShouldReturnDimensionsExceeded()
    {
        // Arrange: IHDR declaring Width = 2000, Height = 4097
        var ihdrData = CreateIhdrData(width: 2000, height: 4097);
        using var stream = CreatePngStream(
            ("IHDR", ihdrData),
            ("IDAT", [0x78, 0x9C, 0x63, 0x00, 0x00, 0x00, 0x02, 0x00, 0x01]),
            ("IEND", []));

        // Act
        var result = await ImageDecoder.DecodeAsync(stream, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorCode, Is.EqualTo("CareTask.PhotoAttachment.DimensionsExceeded"),
                "Image with Height = 4097 must be rejected in preflight with DimensionsExceeded.");
        });
    }

    /// <summary>
    /// UT-EXV-038 (Boundary - Valid 4096x1 Image): Image with Width = 4096, Height = 1.
    /// Exactly matches the upper boundary ceiling; succeeds preflight identification and decoding.
    /// SPEC §3.2 PHOTO-03, ERR-11, AC-06.
    /// </summary>
    [Test]
    public async Task DecodeAsync_WithValidBoundary4096x1_ShouldSucceed()
    {
        // Arrange: Valid 4096x1 grayscale PNG with real compressed raster and valid CRCs
        using var stream = CreateValidGrayscalePngStream(width: 4096, height: 1);

        // Act
        var result = await ImageDecoder.DecodeAsync(stream, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True, "Boundary 4096x1 image must decode successfully.");
            Assert.That(result.Width, Is.EqualTo(4096));
            Assert.That(result.Height, Is.EqualTo(1));
            Assert.That(result.MimeType, Is.EqualTo("image/png"));
            Assert.That(result.ErrorCode, Is.Null);
        });
    }

    /// <summary>
    /// UT-EXV-038 (Boundary - Valid 1x4096 Image): Image with Width = 1, Height = 4096.
    /// Exactly matches the upper boundary ceiling; succeeds preflight identification and decoding.
    /// SPEC §3.2 PHOTO-03, ERR-11, AC-06.
    /// </summary>
    [Test]
    public async Task DecodeAsync_WithValidBoundary1x4096_ShouldSucceed()
    {
        // Arrange: Valid 1x4096 grayscale PNG with real compressed raster and valid CRCs
        using var stream = CreateValidGrayscalePngStream(width: 1, height: 4096);

        // Act
        var result = await ImageDecoder.DecodeAsync(stream, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True, "Boundary 1x4096 image must decode successfully.");
            Assert.That(result.Width, Is.EqualTo(1));
            Assert.That(result.Height, Is.EqualTo(4096));
            Assert.That(result.MimeType, Is.EqualTo("image/png"));
            Assert.That(result.ErrorCode, Is.Null);
        });
    }

    #endregion

    #region UT-EXV-039: Shortread / Premature EOF / IEND Before IDAT / Negative Chunk Length

    /// <summary>
    /// UT-EXV-039 (Abnormal - IEND before IDAT): PNG stream where IEND chunk appears before IDAT.
    /// Detects malformed structure; returns CareTask.PhotoAttachment.InvalidImageEnvelope (400 Bad Request).
    /// SPEC §3.2 PHOTO-03, ERR-12, AC-06.
    /// </summary>
    [Test]
    public void ScanPngChunks_WithIendBeforeIdat_ShouldReturnInvalidOrUnproven()
    {
        // Arrange: Signature + IHDR + IEND (no IDAT)
        var ihdrData = CreateIhdrData(100, 100);
        using var stream = CreatePngStream(
            ("IHDR", ihdrData),
            ("IEND", []));

        // Act
        var result = ImageDecoder.ScanPngChunks(stream);

        // Assert
        Assert.That(result, Is.EqualTo(PngScanResult.InvalidOrUnproven),
            "PNG with IEND encountered before IDAT must be flagged as InvalidOrUnproven.");
    }

    /// <summary>
    /// UT-EXV-039 (Abnormal - Premature EOF / Truncated Chunk Header):
    /// Chunk length header truncated before completing 8 bytes.
    /// </summary>
    [Test]
    public void ScanPngChunks_WithTruncatedChunkHeader_ShouldReturnInvalidOrUnproven()
    {
        // Arrange: Signature + IHDR + only 3 bytes of next chunk length
        var ihdrData = CreateIhdrData(100, 100);
        using var ms = new MemoryStream();
        ms.Write(PngSignature);
        WriteChunk(ms, "IHDR", ihdrData);
        ms.Write([0x00, 0x00, 0x01]); // truncated 3 bytes instead of 8 (length + type)
        ms.Position = 0;

        // Act
        var result = ImageDecoder.ScanPngChunks(ms);

        // Assert
        Assert.That(result, Is.EqualTo(PngScanResult.InvalidOrUnproven),
            "Premature EOF during chunk header read must fail closed as InvalidOrUnproven.");
    }

    /// <summary>
    /// UT-EXV-039 (Abnormal - Negative / Overflow Chunk Length):
    /// Chunk declaring negative length (bit 31 set) must fail closed as InvalidOrUnproven.
    /// </summary>
    [Test]
    public void ScanPngChunks_WithNegativeChunkLength_ShouldReturnInvalidOrUnproven()
    {
        // Arrange: Signature + IHDR + chunk declaring length 0x80000000 (negative in 32-bit signed int)
        var ihdrData = CreateIhdrData(100, 100);
        using var ms = new MemoryStream();
        ms.Write(PngSignature);
        WriteChunk(ms, "IHDR", ihdrData);

        // Write chunk header with 0x80, 0x00, 0x00, 0x01 (overflow length)
        ms.Write([0x80, 0x00, 0x00, 0x01]);
        ms.Write(Encoding.ASCII.GetBytes("tEXt"));
        ms.Position = 0;

        // Act
        var result = ImageDecoder.ScanPngChunks(ms);

        // Assert
        Assert.That(result, Is.EqualTo(PngScanResult.InvalidOrUnproven),
            "Negative or overflow chunk length must fail closed as InvalidOrUnproven.");
    }

    #endregion

    #region UT-EXV-040: Excessive PNG Chunks (> 1000 Chunks Budget)

    /// <summary>
    /// UT-EXV-040 (Abnormal): PNG stream with excessive chunks (> 1000 chunks before IDAT budget exceeded).
    /// Chunk scanning budget exhausted; flags InvalidOrUnproven; returns CareTask.PhotoAttachment.InvalidImageEnvelope.
    /// SPEC §3.2 PHOTO-03, ERR-12, AC-06.
    /// </summary>
    [Test]
    public void ScanPngChunks_WhenExceeding1000ChunksBudget_ShouldReturnInvalidOrUnproven()
    {
        // Arrange: Signature + IHDR + 1001 ancillary chunks (e.g. tEXt) before IDAT
        using var ms = new MemoryStream();
        ms.Write(PngSignature);
        WriteChunk(ms, "IHDR", CreateIhdrData(50, 50));

        var textData = Encoding.ASCII.GetBytes("Comment=TestValue");
        for (var i = 0; i < 1001; i++)
        {
            WriteChunk(ms, "tEXt", textData);
        }

        // Append IDAT after exceeding budget
        WriteChunk(ms, "IDAT", [0x78, 0x9C, 0x63, 0x00, 0x00, 0x00, 0x02, 0x00, 0x01]);
        WriteChunk(ms, "IEND", []);
        ms.Position = 0;

        // Act
        var result = ImageDecoder.ScanPngChunks(ms);

        // Assert
        Assert.That(result, Is.EqualTo(PngScanResult.InvalidOrUnproven),
            "PNG chunk stream exceeding 1000 chunks budget before IDAT must be rejected as InvalidOrUnproven.");
    }

    #endregion

    #region Synthetic Stream & Standard CRC-32 Helpers

    private static byte[] CreateIhdrData(int width, int height)
    {
        var buffer = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(buffer.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(buffer.AsSpan(4, 4), height);
        buffer[8] = 8; // Bit depth: 8
        buffer[9] = 2; // Color type: 2 (Truecolor RGB)
        buffer[10] = 0; // Compression: Deflate
        buffer[11] = 0; // Filter: Adaptive
        buffer[12] = 0; // Interlace: None
        return buffer;
    }

    private static MemoryStream CreatePngStream(params (string Type, byte[] Data)[] chunks)
    {
        var ms = new MemoryStream();
        ms.Write(PngSignature);

        foreach (var (type, data) in chunks)
        {
            WriteChunk(ms, type, data);
        }

        ms.Position = 0;
        return ms;
    }

    private static MemoryStream CreateValidGrayscalePngStream(int width, int height)
    {
        var ms = new MemoryStream();
        ms.Write(PngSignature);

        // IHDR: ColorType = 0 (Grayscale), BitDepth = 8
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4, 4), height);
        ihdr[8] = 8; // 8-bit
        ihdr[9] = 0; // Grayscale
        ihdr[10] = 0; // Deflate
        ihdr[11] = 0; // Standard filter
        ihdr[12] = 0; // No interlace
        WriteChunk(ms, "IHDR", ihdr);

        // Build scanline raw raster: for each row, 1 byte filter (0x00) + width bytes pixel data (0x80)
        using (var compressedMs = new MemoryStream())
        {
            using (var zlib = new ZLibStream(compressedMs, CompressionLevel.Fastest, leaveOpen: true))
            {
                var row = new byte[1 + width];
                row[0] = 0x00; // Filter None
                Array.Fill(row, (byte)0x80, 1, width);

                for (var r = 0; r < height; r++)
                {
                    zlib.Write(row, 0, row.Length);
                }
            }

            var idatBytes = compressedMs.ToArray();
            WriteChunk(ms, "IDAT", idatBytes);
        }

        WriteChunk(ms, "IEND", []);
        ms.Position = 0;
        return ms;
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        var lengthBytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(lengthBytes, data.Length);
        stream.Write(lengthBytes);

        var typeBytes = Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes);

        if (data.Length > 0)
        {
            stream.Write(data);
        }

        // Standard ISO 3309 CRC-32 calculated over chunk type + chunk data
        var crc = CalculateCrc32(typeBytes, data);
        var crcBytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc);
        stream.Write(crcBytes);
    }

    private static uint CalculateCrc32(byte[] typeBytes, byte[] dataBytes)
    {
        var crc = 0xFFFFFFFF;

        void Update(ReadOnlySpan<byte> bytes)
        {
            for (var i = 0; i < bytes.Length; i++)
            {
                var b = bytes[i];
                crc ^= b;
                for (var j = 0; j < 8; j++)
                {
                    crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
                }
            }
        }

        Update(typeBytes);
        Update(dataBytes);
        return ~crc;
    }

    private static MemoryStream CreateWebPStream(bool hasVp8X, bool isAnimated)
    {
        var ms = new MemoryStream();
        // RIFF header
        ms.Write(Encoding.ASCII.GetBytes("RIFF"));
        var fileSizeSpan = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(fileSizeSpan, 100);
        ms.Write(fileSizeSpan);
        ms.Write(Encoding.ASCII.GetBytes("WEBP"));

        if (hasVp8X)
        {
            ms.Write(Encoding.ASCII.GetBytes("VP8X"));
            var chunkSizeSpan = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(chunkSizeSpan, 10);
            ms.Write(chunkSizeSpan);

            var flags = (byte)(isAnimated ? 0x02 : 0x00); // Bit 1 = Animation
            ms.WriteByte(flags);
            ms.Write(new byte[3]); // 24-bit reserved
            ms.Write(new byte[6]); // 24-bit canvas width-1, 24-bit canvas height-1
        }

        ms.Position = 0;
        return ms;
    }

    #endregion
}
