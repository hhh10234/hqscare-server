using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Services;
using HQSCare.Infrastructure.UnitTests.Harness;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Services;

/// <summary>
/// Unit tests for <see cref="OutOfProcessImageValidator"/> verifying strict 4096-byte IPC framing,
/// READY handshake protocol, shortread and chunked read handling, response schema and semantic consistency guards,
/// error code allowlist mapping, and caller input stream ownership preservation on success, failure, and cancellation.
/// Mapped to Report-5.1_Unit-Test cases UT-DEC-006..008.
/// </summary>
[TestFixture]
public class OutOfProcessImageValidatorTests
{
    private MockProcessLauncher _processLauncher = null!;
    private MockJobObjectService _jobObjectService = null!;
    private ControllableTimeProvider _timeProvider = null!;
    private IOptions<DecoderWorkerOptions> _options = null!;
    private DecoderWorkerPool _pool = null!;

    [SetUp]
    public void SetUp()
    {
        _processLauncher = new MockProcessLauncher();
        _jobObjectService = new MockJobObjectService();
        _timeProvider = new ControllableTimeProvider();

        _options = Microsoft.Extensions.Options.Options.Create(new DecoderWorkerOptions
        {
            ExecutablePath = "C:\\fake\\HQSCare.DecoderWorker.exe",
            MaxConcurrentWorkers = 5,
            MaxQueueLength = 10,
            HardTimeout = TimeSpan.FromSeconds(2.0),
            ExitReaperTimeout = TimeSpan.FromMilliseconds(500)
        });

        _pool = new DecoderWorkerPool(
            _processLauncher,
            _jobObjectService,
            _timeProvider,
            _options,
            NullLogger<DecoderWorkerPool>.Instance);
    }

    [TearDown]
    public void TearDown()
    {
        _pool.Dispose();
    }

    #region UT-DEC-006: Strict 4096-Byte IPC Framing, READY Handshake & Shortread Guards

    /// <summary>
    /// UT-DEC-006 (Boundary): Worker sends IPC response header with declared length exceeding 4096-byte ceiling.
    /// Transport verifies READY (0x01) signal is exchanged, then worker declares length = 4097 bytes.
    /// Supervisor detects frame length violation before reading body; aborts transport stream;
    /// terminates worker; returns CareTask.PhotoAttachment.DecodeFailed (400 Bad Request via Error.Validation).
    /// SPEC §3.2 PHOTO-03, §4 NFR-02, ERR-13.
    /// </summary>
    [Test]
    public async Task ValidateAsync_WhenDeclaredLengthExceeds4096Bytes_ShouldRejectWithDecodeFailed()
    {
        // Arrange: Worker mock transport returning READY 0x01 then declared length = 4097 bytes
        var transport = new ControllableWorkerTransport();
        transport.SetFramedResponse(declaredLength: 4097, payload: Encoding.UTF8.GetBytes("{\"success\":true}"));

        var validator = CreateValidator(transport);
        using var inputStream = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0]);

        // Act
        var result = await validator.ValidateAsync(inputStream, "image/jpeg", CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True, "Declared length > 4096 bytes must be rejected.");
            Assert.That(result.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.DecodeFailed"),
                "Framing ceiling violation must fail closed with CareTask.PhotoAttachment.DecodeFailed.");
            Assert.That(transport.IsAborted, Is.True, "Transport stream must be aborted immediately upon framing violation.");
            Assert.That(transport.ReadySignalRead, Is.True, "Supervisor must have consumed READY (0x01) before reading frame length.");
        });
    }

    /// <summary>
    /// UT-DEC-006 (Normal Chunked Variant): Worker returns declaredLength bytes delivered across multiple small read chunks (e.g. 1-2 bytes per read).
    /// Supervisor correctly reassembles chunks without prematurely declaring short read or hanging,
    /// completing at declaredLength when pipe remains open.
    /// </summary>
    [Test]
    public async Task ValidateAsync_WhenDeliveredInSmallChunks_ShouldAssembleAndSucceed()
    {
        // Arrange
        var transport = new ControllableWorkerTransport();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            success = true,
            width = 1200,
            height = 800,
            mimeType = "image/png",
            errorCode = (string?)null
        });

        // Deliver payload in small chunks (e.g. 3 bytes per read) with pipe kept open
        transport.SetFramedResponse(payload.Length, payload, maxReadChunkSize: 3, keepPipeOpenAfterPayload: true);

        var validator = CreateValidator(transport);
        using var inputStream = new MemoryStream([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        // Act
        var result = await validator.ValidateAsync(inputStream, "image/png", CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True, "Chunked response must be reassembled successfully.");
            Assert.That(result.Value.Width, Is.EqualTo(1200));
            Assert.That(result.Value.Height, Is.EqualTo(800));
            Assert.That(result.Value.MimeType, Is.EqualTo("image/png"));

            // Assert no extra reads occurred past declaredLength
            Assert.That(transport.ExtraReadAttemptCount, Is.EqualTo(0),
                "Supervisor must stop reading upon reaching declaredLength without attempting extra reads to EOF while pipe remains open.");

            // Assert exact request length prefix (4 bytes) + exact payload bytes match inputStream
            var captured = transport.CapturedWorkerInput.ToArray();
            Assert.That(captured.Length, Is.EqualTo(4 + inputStream.Length),
                "Supervisor must write exactly 4-byte LittleEndian length prefix followed by complete input stream payload.");
            var sentLength = BinaryPrimitives.ReadInt32LittleEndian(captured.AsSpan(0, 4));
            Assert.That(sentLength, Is.EqualTo((int)inputStream.Length),
                "4-byte LittleEndian prefix must match input stream length.");
            Assert.That(captured.AsSpan(4).ToArray(), Is.EqualTo(inputStream.ToArray()),
                "Transmitted payload bytes must match input stream exactly.");
        });
    }

    /// <summary>
    /// UT-DEC-006 (Abnormal Premature EOF): Worker sends declared length = 200 bytes, but stream returns EOF (0 bytes) after 50 bytes.
    /// Supervisor detects premature stream termination and rejects with CareTask.PhotoAttachment.DecodeFailed.
    /// </summary>
    [Test]
    public async Task ValidateAsync_WhenPrematureEof_ShouldRejectWithDecodeFailed()
    {
        // Arrange: Declared length 200 bytes, but payload stream reaches EOF after 50 bytes
        var transport = new ControllableWorkerTransport();
        var truncatedPayload = new byte[50];
        transport.SetFramedResponse(declaredLength: 200, payload: truncatedPayload, simulatePrematureEof: true);

        var validator = CreateValidator(transport);
        using var inputStream = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0]);

        // Act
        var result = await validator.ValidateAsync(inputStream, "image/jpeg", CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True, "Premature EOF must be rejected.");
            Assert.That(result.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.DecodeFailed"),
                "Premature EOF / shortread must fail closed with CareTask.PhotoAttachment.DecodeFailed.");
        });
    }

    /// <summary>
    /// UT-DEC-006 (Premature Worker Exit Before Pipe Connection - Review 30):
    /// Worker process exits prematurely (e.g. crash exit code 139) while server is waiting in CreateServerStreamAsync.
    /// Supervisor exit callback cancels CreateServerStreamAsync immediately without waiting for 2.0s hard watchdog,
    /// returning CareTask.PhotoAttachment.DecodeFailed without advancing TimeProvider to 2.0s.
    /// </summary>
    [Test]
    public async Task ValidateAsync_WhenWorkerProcessExitsBeforePipeConnection_ShouldReturnDecodeFailedImmediately()
    {
        // Arrange
        MockProcessHandle? crashingProc = null;
        _processLauncher.CustomSpawner = (exe, args) =>
        {
            crashingProc = new MockProcessHandle(1139, exe, args)
            {
                AutoCompleteOnWaitForExit = false
            };
            return crashingProc;
        };

        var transportFactory = new BlockingConnectTransportFactory(() => crashingProc!.CompleteExit(139));
        var validator = CreateValidator(transportFactory);
        using var inputStream = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0]);

        // Act (do NOT advance _timeProvider to 2.0s hard watchdog)
        var result = await validator.ValidateAsync(inputStream, "image/jpeg", CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True, "Premature worker exit before pipe connection must fail closed.");
            Assert.That(result.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.DecodeFailed"),
                "Premature worker exit before IPC connection must return CareTask.PhotoAttachment.DecodeFailed instead of DecodeTimeout.");
            Assert.That(crashingProc, Is.Not.Null);
            Assert.That(crashingProc!.HasExited, Is.True);
            Assert.That(crashingProc.DisposeCount, Is.EqualTo(1),
                "Exited worker wrapper must be reaped and disposed cleanly.");
            Assert.That(_pool.ActiveSlotCount, Is.EqualTo(0));
            Assert.That(_pool.AvailablePermitCount, Is.EqualTo(5),
                "Reaped slot whose process exited before action admission must release permit.");
        });
    }

    /// <summary>
    /// UT-DEC-006 (Worker Hang Before Pipe Connection - Review 31):
    /// Worker process starts cleanly without exiting, then hangs inside CreateServerStreamAsync past 2.0s hard watchdog.
    /// Hard watchdog must cancel before killing the process so it returns CareTask.PhotoAttachment.DecodeTimeout instead of DecodeFailed.
    /// </summary>
    [Test]
    public async Task ValidateAsync_WhenWorkerHangsBeforePipeConnectionExceeding2Seconds_ShouldReturnDecodeTimeout()
    {
        // Arrange
        var connectEnteredTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transportFactory = new BlockingConnectTransportFactory(() => connectEnteredTcs.TrySetResult());
        var validator = CreateValidator(transportFactory);
        using var inputStream = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0]);

        // Act
        var validateTask = validator.ValidateAsync(inputStream, "image/jpeg", CancellationToken.None);
        await connectEnteredTcs.Task;
        _timeProvider.Advance(TimeSpan.FromSeconds(2.1));
        var result = await validateTask;

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True, "Worker hang exceeding 2.0s hard watchdog must fail.");
            Assert.That(result.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.DecodeTimeout"),
                "Pre-connection hang exceeding 2.0s must return CareTask.PhotoAttachment.DecodeTimeout rather than DecodeFailed.");
            Assert.That(_processLauncher.SpawnedProcesses.Count, Is.EqualTo(1));
            Assert.That(_processLauncher.SpawnedProcesses[0].KillCalled, Is.True,
                "Hard watchdog timeout must kill the hung worker process.");
            Assert.That(_processLauncher.SpawnedProcesses[0].DisposeCount, Is.EqualTo(1),
                "Killed worker wrapper must be reaped and disposed cleanly.");
            Assert.That(_pool.ActiveSlotCount, Is.EqualTo(0));
            Assert.That(_pool.AvailablePermitCount, Is.EqualTo(5),
                "Reaped slot must release execution permit.");
        });
    }

    #endregion

    #region UT-DEC-007: Strict Response Schema & Semantic Consistency Guards

    /// <summary>
    /// UT-DEC-007 (Semantic Inconsistency - Non-Positive Dimensions): Worker returns success = true but width &lt;= 0 or height &lt;= 0.
    /// Strict supervisor semantic validation rejects inconsistent payload; fails closed with CareTask.PhotoAttachment.DecodeFailed.
    /// </summary>
    [TestCase(0, 100)]
    [TestCase(100, 0)]
    [TestCase(-1, 100)]
    [TestCase(100, -1)]
    public async Task ValidateAsync_WhenSuccessTrueButDimensionsNonPositive_ShouldRejectWithDecodeFailed(int width, int height)
    {
        // Arrange
        var transport = new ControllableWorkerTransport();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            success = true,
            width,
            height,
            mimeType = "image/jpeg",
            errorCode = (string?)null
        });
        transport.SetFramedResponse(payload.Length, payload);

        var validator = CreateValidator(transport);
        using var inputStream = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0]);

        // Act
        var result = await validator.ValidateAsync(inputStream, "image/jpeg", CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.DecodeFailed"),
                "Non-positive dimensions on success=true must be rejected as semantically inconsistent.");
        });
    }

    /// <summary>
    /// UT-DEC-007 (Semantic Inconsistency - Dimensions Exceeding Ceiling 4096): Worker returns success = true but width > 4096 or height > 4096.
    /// Supervisor rejects payload violating dimension ceiling; fails closed with CareTask.PhotoAttachment.DecodeFailed.
    /// </summary>
    [TestCase(4097, 100)]
    [TestCase(100, 4097)]
    [TestCase(8000, 8000)]
    public async Task ValidateAsync_WhenSuccessTrueButDimensionsExceedCeiling_ShouldRejectWithDecodeFailed(int width, int height)
    {
        // Arrange
        var transport = new ControllableWorkerTransport();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            success = true,
            width,
            height,
            mimeType = "image/jpeg",
            errorCode = (string?)null
        });
        transport.SetFramedResponse(payload.Length, payload);

        var validator = CreateValidator(transport);
        using var inputStream = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0]);

        // Act
        var result = await validator.ValidateAsync(inputStream, "image/jpeg", CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.DecodeFailed"),
                "Dimensions > 4096 on success=true must be rejected as semantically inconsistent.");
        });
    }

    /// <summary>
    /// UT-DEC-007 (Semantic Inconsistency - Invalid Mime Type): Worker returns success = true with invalid/non-image MIME.
    /// </summary>
    [TestCase(null)]
    [TestCase("")]
    [TestCase("application/pdf")]
    [TestCase("text/html")]
    public async Task ValidateAsync_WhenSuccessTrueButMimeTypeInvalid_ShouldRejectWithDecodeFailed(string? mimeType)
    {
        // Arrange
        var transport = new ControllableWorkerTransport();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            success = true,
            width = 800,
            height = 600,
            mimeType,
            errorCode = (string?)null
        });
        transport.SetFramedResponse(payload.Length, payload);

        var validator = CreateValidator(transport);
        using var inputStream = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0]);

        // Act
        var result = await validator.ValidateAsync(inputStream, "image/jpeg", CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.DecodeFailed"),
                "Invalid MIME type on success=true must fail closed.");
        });
    }

    /// <summary>
    /// UT-DEC-007 (Semantic Inconsistency): Worker returns success = true but includes an errorCode.
    /// </summary>
    [Test]
    public async Task ValidateAsync_WhenSuccessTrueButErrorCodeNotNull_ShouldRejectWithDecodeFailed()
    {
        // Arrange
        var transport = new ControllableWorkerTransport();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            success = true,
            width = 800,
            height = 600,
            mimeType = "image/jpeg",
            errorCode = "CareTask.PhotoAttachment.DimensionsExceeded"
        });
        transport.SetFramedResponse(payload.Length, payload);

        var validator = CreateValidator(transport);
        using var inputStream = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0]);

        // Act
        var result = await validator.ValidateAsync(inputStream, "image/jpeg", CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.DecodeFailed"),
                "success=true with non-null errorCode must fail closed with CareTask.PhotoAttachment.DecodeFailed.");
        });
    }

    /// <summary>
    /// UT-DEC-007 (Semantic Inconsistency): Worker returns success = false but errorCode is null.
    /// </summary>
    [Test]
    public async Task ValidateAsync_WhenSuccessFalseButErrorCodeNull_ShouldRejectWithDecodeFailed()
    {
        // Arrange
        var transport = new ControllableWorkerTransport();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            success = false,
            width = 0,
            height = 0,
            mimeType = (string?)null,
            errorCode = (string?)null
        });
        transport.SetFramedResponse(payload.Length, payload);

        var validator = CreateValidator(transport);
        using var inputStream = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0]);

        // Act
        var result = await validator.ValidateAsync(inputStream, "image/jpeg", CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.DecodeFailed"),
                "success=false with null errorCode must fail closed with CareTask.PhotoAttachment.DecodeFailed.");
        });
    }

    /// <summary>
    /// UT-DEC-007 (Error Allowlist Mapping): Worker returns non-allowlisted arbitrary error code.
    /// Supervisor must map unrecognized errors to canonical CareTask.PhotoAttachment.DecodeFailed.
    /// </summary>
    [Test]
    public async Task ValidateAsync_WhenErrorCodeNotInAllowlist_ShouldMapToDecodeFailed()
    {
        // Arrange
        var transport = new ControllableWorkerTransport();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            success = false,
            width = 0,
            height = 0,
            mimeType = (string?)null,
            errorCode = "Arbitrary.Uncanonical.Error"
        });
        transport.SetFramedResponse(payload.Length, payload);

        var validator = CreateValidator(transport);
        using var inputStream = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0]);

        // Act
        var result = await validator.ValidateAsync(inputStream, "image/jpeg", CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.DecodeFailed"),
                "Unrecognized worker errorCode must be normalized to CareTask.PhotoAttachment.DecodeFailed.");
        });
    }

    /// <summary>
    /// UT-DEC-007 (Allowlisted Error Passthrough): Worker returns canonical allowlisted error code.
    /// Supervisor preserves the canonical domain error code.
    /// </summary>
    [TestCase("CareTask.PhotoAttachment.DimensionsExceeded")]
    [TestCase("CareTask.PhotoAttachment.AnimatedImagesNotAllowed")]
    [TestCase("CareTask.PhotoAttachment.InvalidImageEnvelope")]
    [TestCase("CareTask.PhotoAttachment.DecodeFailed")]
    public async Task ValidateAsync_WhenErrorCodeInAllowlist_ShouldPreserveCanonicalError(string canonicalErrorCode)
    {
        // Arrange
        var transport = new ControllableWorkerTransport();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            success = false,
            width = 0,
            height = 0,
            mimeType = (string?)null,
            errorCode = canonicalErrorCode
        });
        transport.SetFramedResponse(payload.Length, payload);

        var validator = CreateValidator(transport);
        using var inputStream = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0]);

        // Act
        var result = await validator.ValidateAsync(inputStream, "image/jpeg", CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(canonicalErrorCode),
                $"Allowlisted error code '{canonicalErrorCode}' must be preserved.");
        });
    }

    #endregion

    #region UT-DEC-008: Stream Ownership, Exact MemoryStream Guard & Preservation Contract

    /// <summary>
    /// UT-DEC-008 (Success): Caller passes exact MemoryStream with non-public buffer to OutOfProcessImageValidator.ValidateAsync.
    /// Exact type guard passes; input stream is NOT disposed (CanRead == true, CanSeek == true);
    /// stream position is rewound/preserved (Position == 0) after pipe reader has completely stopped;
    /// caller retains ownership, non-public buffer is accepted without requiring GetBuffer(), and data is fully readable intact.
    /// SPEC §3.2 PHOTO-03, review19.
    /// </summary>
    [Test]
    public async Task ValidateAsync_OnSuccess_ShouldPreserveCallerInputStreamOwnershipAndPosition()
    {
        // Arrange
        var transport = new ControllableWorkerTransport();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            success = true,
            width = 1920,
            height = 1080,
            mimeType = "image/jpeg",
            errorCode = (string?)null
        });
        transport.SetFramedResponse(payload.Length, payload);

        var validator = CreateValidator(transport);

        var testBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x01, 0x02, 0x03, 0x04 };
        // Exact MemoryStream with non-public buffer (publiclyVisible: false)
        using var exactMemoryStream = new MemoryStream(testBytes, 0, testBytes.Length, writable: false, publiclyVisible: false);
        exactMemoryStream.Position = 0;

        // Verify non-public buffer acceptance invariant before call: GetBuffer throws UnauthorizedAccessException
        Assert.That(() => exactMemoryStream.GetBuffer(), Throws.TypeOf<UnauthorizedAccessException>(),
            "Stream must have non-public buffer to verify acceptance without requiring GetBuffer().");

        // Act
        var result = await validator.ValidateAsync(exactMemoryStream, "image/jpeg", CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True, "Valid response should succeed.");
            Assert.That(exactMemoryStream.CanRead, Is.True, "Caller stream must NOT be disposed by validator on success.");
            Assert.That(exactMemoryStream.CanSeek, Is.True, "Caller stream must remain seekable.");
            Assert.That(exactMemoryStream.Position, Is.EqualTo(0), "Caller stream position must be rewound to beginning.");
            Assert.That(result.Value.Width, Is.EqualTo(1920));
            Assert.That(result.Value.Height, Is.EqualTo(1080));
            Assert.That(result.Value.MimeType, Is.EqualTo("image/jpeg"));
            Assert.That(result.Value.FileSizeBytes, Is.EqualTo(testBytes.Length));

            // Strengthen preservation data read on success outcome
            var readBackBuffer = new byte[testBytes.Length];
            var bytesRead = exactMemoryStream.Read(readBackBuffer, 0, readBackBuffer.Length);
            Assert.That(bytesRead, Is.EqualTo(testBytes.Length));
            Assert.That(readBackBuffer, Is.EqualTo(testBytes), "Caller must be able to read entire stream payload intact.");
            exactMemoryStream.Position = 0;
        });
    }

    /// <summary>
    /// UT-DEC-008 (Failure): When validation fails (e.g. decoding failed or invalid envelope),
    /// exact MemoryStream with non-public buffer is NOT disposed and position is rewound to 0 after reader stops,
    /// and caller is able to read entire stream payload intact after failure.
    /// </summary>
    [Test]
    public async Task ValidateAsync_OnFailure_ShouldPreserveCallerInputStreamOwnershipAndPosition()
    {
        // Arrange: Worker returns decode failure
        var transport = new ControllableWorkerTransport();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            success = false,
            width = 0,
            height = 0,
            mimeType = (string?)null,
            errorCode = "CareTask.PhotoAttachment.DecodeFailed"
        });
        transport.SetFramedResponse(payload.Length, payload);

        var validator = CreateValidator(transport);

        var testBytes = new byte[] { 0xDE, 0xAD, 0xBE, 0xEF };
        // Exact MemoryStream with non-public buffer (publiclyVisible: false)
        using var exactMemoryStream = new MemoryStream(testBytes, 0, testBytes.Length, writable: false, publiclyVisible: false);
        exactMemoryStream.Position = 0;

        // Verify non-public buffer acceptance invariant before call: GetBuffer throws UnauthorizedAccessException
        Assert.That(() => exactMemoryStream.GetBuffer(), Throws.TypeOf<UnauthorizedAccessException>(),
            "Stream must have non-public buffer to verify acceptance without requiring GetBuffer().");

        // Act
        var result = await validator.ValidateAsync(exactMemoryStream, "image/jpeg", CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(exactMemoryStream.CanRead, Is.True, "Caller stream must NOT be disposed on validation failure.");
            Assert.That(exactMemoryStream.CanSeek, Is.True, "Caller stream must remain seekable.");
            Assert.That(exactMemoryStream.Position, Is.EqualTo(0), "Caller stream position must be rewound to beginning.");

            // Strengthen preservation data read on failure outcome
            var readBackBuffer = new byte[testBytes.Length];
            var bytesRead = exactMemoryStream.Read(readBackBuffer, 0, readBackBuffer.Length);
            Assert.That(bytesRead, Is.EqualTo(testBytes.Length));
            Assert.That(readBackBuffer, Is.EqualTo(testBytes), "Caller must be able to read entire stream payload intact after failure.");
            exactMemoryStream.Position = 0;
        });
    }

    /// <summary>
    /// UT-DEC-008 (Cancellation): When operation is cancelled by caller CancellationToken in-flight during active read/transmission,
    /// exact MemoryStream with non-public buffer is NOT disposed, position is rewound to 0 after reader has stopped,
    /// and caller retains ownership and can read original data intact.
    /// Cancels only after input stream has advanced (Position > 0) and at least one payload byte beyond 4-byte header is transmitted.
    /// Caller does not perform concurrent read/write/seek/dispose during await; deterministic reader stop barrier coordinates clean exit.
    /// </summary>
    [Test]
    public async Task ValidateAsync_OnCancellation_ShouldPreserveCallerInputStreamOwnershipAndPosition()
    {
        // Arrange
        var transport = new ControllableWorkerTransport();
        var validator = CreateValidator(transport);

        using var cts = new CancellationTokenSource();
        var testBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x01, 0x02, 0x03, 0x04 };
        // Exact MemoryStream with non-public buffer (publiclyVisible: false)
        using var exactMemoryStream = new MemoryStream(testBytes, 0, testBytes.Length, writable: false, publiclyVisible: false);
        exactMemoryStream.Position = 0;

        // Verify non-public buffer acceptance invariant before call
        Assert.That(() => exactMemoryStream.GetBuffer(), Throws.TypeOf<UnauthorizedAccessException>(),
            "Stream must have non-public buffer to verify acceptance without requiring GetBuffer().");

        transport.SetFramedResponse(0, []);
        var payloadWritten = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseWrite = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writeStopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        long inputPositionObservedDuringTransmission = 0;
        int capturedBytesObservedDuringTransmission = 0;

        // Observe input progress on the transport execution path, not concurrently from the caller.
        transport.OnWriteAsyncCallback = async () =>
        {
            if (transport.CapturedWorkerInput.Length > 4)
            {
                inputPositionObservedDuringTransmission = exactMemoryStream.Position;
                capturedBytesObservedDuringTransmission = (int)transport.CapturedWorkerInput.Length;
                payloadWritten.TrySetResult();
                try
                {
                    await releaseWrite.Task.WaitAsync(TimeSpan.FromSeconds(5));
                }
                finally
                {
                    writeStopped.TrySetResult();
                }
            }
        };

        var validationTask = validator.ValidateAsync(exactMemoryStream, "image/jpeg", cts.Token);
        var cancellationObserved = false;
        try
        {
            var firstCompleted = await Task.WhenAny(payloadWritten.Task, validationTask);
            Assert.That(firstCompleted, Is.SameAs(payloadWritten.Task),
                "Validation must reach payload transmission before the cancellation oracle can run.");
            Assert.That(inputPositionObservedDuringTransmission, Is.GreaterThan(0),
                "Input must advance before caller cancellation is requested.");
            Assert.That(capturedBytesObservedDuringTransmission, Is.GreaterThan(4),
                "Payload bytes beyond the header must be written before caller cancellation is requested.");
            await cts.CancelAsync();
            Assert.That(validationTask.IsCompleted, Is.False,
                "Validation must not return ownership while payload transmission is still in flight.");
        }
        finally
        {
            releaseWrite.TrySetResult();
            try
            {
                await validationTask;
            }
            catch (OperationCanceledException)
            {
                cancellationObserved = true;
            }
        }

        await writeStopped.Task;
        Assert.That(cancellationObserved, Is.True, "Caller cancellation must propagate after transmission stops.");

        // Read the caller stream only after validation and the held transmission have stopped.
        Assert.Multiple(() =>
        {
            Assert.That(inputPositionObservedDuringTransmission, Is.GreaterThan(0),
                "Input stream position must have advanced beyond 0 during active reading prior to cancellation.");
            Assert.That(capturedBytesObservedDuringTransmission, Is.GreaterThan(4),
                "At least one byte of image payload must have been transmitted over the pipe beyond the 4-byte header before cancellation.");
            Assert.That(exactMemoryStream.CanRead, Is.True, "Caller stream must NOT be disposed on cancellation.");
            Assert.That(exactMemoryStream.CanSeek, Is.True, "Caller stream must remain seekable.");
            Assert.That(exactMemoryStream.Position, Is.EqualTo(0), "Caller stream position must be rewound to beginning (Position == 0) after cancellation.");

            var readBackBuffer = new byte[testBytes.Length];
            var bytesRead = exactMemoryStream.Read(readBackBuffer, 0, readBackBuffer.Length);
            Assert.That(bytesRead, Is.EqualTo(testBytes.Length));
            Assert.That(readBackBuffer, Is.EqualTo(testBytes), "Caller must be able to read entire stream payload intact after cancellation.");
            exactMemoryStream.Position = 0;
        });
    }

    /// <summary>
    /// UT-DEC-008 (Exact Type Guard &amp; Rejection): When caller passes null, non-MemoryStream Stream, or a MemoryStream subclass,
    /// OutOfProcessImageValidator.ValidateAsync must reject immediately at line 1 with CareTask.PhotoAttachment.InvalidImageEnvelope.
    /// Strictly asserts: zero virtual property/method calls (no CanRead, CanSeek, Length, Position, Read, Seek, async read, or dispose dispatch),
    /// rejected stream is NOT rewound, and no worker process is started (no-worker-start oracle).
    /// review19 oracle: typeof(MemoryStream) exact check; subclasses rejected.
    /// </summary>
    [Test]
    public async Task ValidateAsync_WhenInputIsNotExactMemoryStream_ShouldFailClosedAtLine1WithoutVirtualAccessOrRewind()
    {
        // Arrange
        var transport = new ControllableWorkerTransport();
        var validator = CreateValidator(transport);
        var testBytes = new byte[] { 0x01, 0x02, 0x03, 0x04 };

        // Act & Assert Variant 1: null stream
        var nullResult = await validator.ValidateAsync(null!, "image/jpeg", CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(nullResult.IsFailure, Is.True, "Null stream must be rejected.");
            Assert.That(nullResult.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.InvalidImageEnvelope"),
                "Null stream must return CareTask.PhotoAttachment.InvalidImageEnvelope.");
            Assert.That(_processLauncher.SpawnedProcesses.Count, Is.EqualTo(0),
                "No worker process should be spawned when null stream is passed.");
            Assert.That(_jobObjectService.AssignedProcesses.Count, Is.EqualTo(0),
                "No process should be assigned to Job Object when null stream is passed.");
            Assert.That(_pool.ActiveSlotCount, Is.EqualTo(0),
                "No pool slot should be leased when null stream is passed.");
        });

        // Act & Assert Variant 2: Custom non-MemoryStream Stream
        var customStream = new TestCustomStream(testBytes, initialPosition: 2);
        var customResult = await validator.ValidateAsync(customStream, "image/jpeg", CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(customResult.IsFailure, Is.True, "Custom Stream must be rejected.");
            Assert.That(customResult.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.InvalidImageEnvelope"),
                "Custom Stream must return CareTask.PhotoAttachment.InvalidImageEnvelope.");
            Assert.That(customStream.VirtualMemberAccessed, Is.False,
                "Type guard at line 1 must reject custom stream BEFORE accessing any virtual properties, methods, async reads, or disposal.");
            Assert.That(customStream.IsDisposed, Is.False,
                "Rejected custom stream must NOT be disposed.");
            Assert.That(customStream.PositionDirect, Is.EqualTo(2),
                "Rejected custom stream must NOT be rewound.");
            Assert.That(_processLauncher.SpawnedProcesses.Count, Is.EqualTo(0),
                "No worker process should be spawned when custom stream is passed.");
            Assert.That(_jobObjectService.AssignedProcesses.Count, Is.EqualTo(0),
                "No process should be assigned to Job Object when custom stream is passed.");
            Assert.That(_pool.ActiveSlotCount, Is.EqualTo(0),
                "No pool slot should be leased when custom stream is passed.");
        });

        // Act & Assert Variant 3: MemoryStream Subclass (Unsealed BCL Hazard)
        var subclassStream = new TestMemoryStreamSubclass(testBytes, initialPosition: 3);
        var subclassResult = await validator.ValidateAsync(subclassStream, "image/jpeg", CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(subclassResult.IsFailure, Is.True, "MemoryStream subclass must be rejected (is-check is forbidden).");
            Assert.That(subclassResult.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.InvalidImageEnvelope"),
                "MemoryStream subclass must return CareTask.PhotoAttachment.InvalidImageEnvelope.");
            Assert.That(subclassStream.VirtualMemberAccessed, Is.False,
                "Type guard at line 1 must reject MemoryStream subclass BEFORE accessing any virtual members, async reads, or disposal.");
            Assert.That(subclassStream.IsDisposed, Is.False,
                "Rejected MemoryStream subclass must NOT be disposed.");
            Assert.That(subclassStream.ActualUnderlyingPosition, Is.EqualTo(3),
                "Rejected MemoryStream subclass must NOT be rewound (verified against actual base.Position).");
            Assert.That(_processLauncher.SpawnedProcesses.Count, Is.EqualTo(0),
                "No worker process should be spawned when MemoryStream subclass is passed.");
            Assert.That(_jobObjectService.AssignedProcesses.Count, Is.EqualTo(0),
                "No process should be assigned to Job Object when MemoryStream subclass is passed.");
            Assert.That(_pool.ActiveSlotCount, Is.EqualTo(0),
                "No pool slot should be leased when MemoryStream subclass is passed.");
        });
    }

    #endregion

    #region Test Doubles & Helpers

    private OutOfProcessImageValidator CreateValidator(IWorkerTransportFactory transportFactory)
    {
        return new OutOfProcessImageValidator(
            _pool,
            transportFactory,
            _options,
            NullLogger<OutOfProcessImageValidator>.Instance,
            _timeProvider);
    }

    /// <summary>
    /// Controllable transport double simulating Named Pipe server stream,
    /// READY 0x01 handshake, controllable chunk sizes, captured outgoing image stream, and premature EOF.
    /// Supports controllable blocking read beyond payload when pipe remains open, asserting zero extra reads.
    /// </summary>
    private sealed class ControllableWorkerTransport : IWorkerTransportFactory, IWorkerTransportSession
    {
        private MemoryStream _responseStream = new();
        private int _maxReadChunkSize;
        private bool _keepPipeOpen;
        private readonly TaskCompletionSource _pipeBlockTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public MemoryStream CapturedWorkerInput { get; } = new();

        public bool IsAborted { get; private set; }

        public bool ReadySignalRead { get; private set; }

        public int ExtraReadAttemptCount { get; private set; }

        public Action? OnWriteCallback { get; set; }

        public Func<Task>? OnWriteAsyncCallback { get; set; }

        public MockProcessHandle? AssociatedProcess { get; set; }

        public void SetFramedResponse(
            int declaredLength,
            byte[] payload,
            bool sendReady = true,
            int maxReadChunkSize = 0,
            bool keepPipeOpenAfterPayload = false,
            bool simulatePrematureEof = false,
            MockProcessHandle? associatedProcess = null)
        {
            _responseStream = new MemoryStream();
            _maxReadChunkSize = maxReadChunkSize;
            _keepPipeOpen = keepPipeOpenAfterPayload;
            AssociatedProcess = associatedProcess;
            ExtraReadAttemptCount = 0;

            if (sendReady)
            {
                _responseStream.WriteByte(0x01); // READY signal byte
            }

            var lengthBuffer = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(lengthBuffer, declaredLength);
            _responseStream.Write(lengthBuffer);

            if (!simulatePrematureEof)
            {
                _responseStream.Write(payload);
            }
            else
            {
                // Write only truncated portion to simulate premature EOF
                _responseStream.Write(payload, 0, Math.Min(payload.Length, 50));
            }

            _responseStream.Position = 0;
        }

        public Task<IWorkerTransportSession> CreateServerStreamAsync(string pipeName, CancellationToken ct = default)
        {
            return Task.FromResult<IWorkerTransportSession>(this);
        }

        public async Task WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
        {
            await CapturedWorkerInput.WriteAsync(buffer, ct);
            OnWriteCallback?.Invoke();
            if (OnWriteAsyncCallback is not null)
            {
                await OnWriteAsyncCallback();
                ct.ThrowIfCancellationRequested();
            }
        }

        public async Task<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (_responseStream.Position == 0 && _responseStream.Length > 0)
            {
                ReadySignalRead = true;
            }

            if (_responseStream.Position >= _responseStream.Length)
            {
                if (_keepPipeOpen)
                {
                    ExtraReadAttemptCount++;
                    // Block controllably beyond payload while pipe remains open (with cancellation/abort release)
                    using var reg = ct.Register(() => _pipeBlockTcs.TrySetCanceled(ct));
                    await _pipeBlockTcs.Task.WaitAsync(ct);
                    return 0;
                }

                return 0;
            }

            int bytesRead;
            if (_maxReadChunkSize > 0 && buffer.Length > _maxReadChunkSize)
            {
                var slice = buffer.Slice(0, _maxReadChunkSize);
                bytesRead = await _responseStream.ReadAsync(slice, ct);
            }
            else
            {
                bytesRead = await _responseStream.ReadAsync(buffer, ct);
            }

            if (_responseStream.Position >= _responseStream.Length && AssociatedProcess != null)
            {
                AssociatedProcess.CompleteExit(0);
            }

            return bytesRead;
        }

        public void Abort()
        {
            IsAborted = true;
            _pipeBlockTcs.TrySetResult();
        }

        public ValueTask DisposeAsync()
        {
            _responseStream.Dispose();
            CapturedWorkerInput.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class BlockingConnectTransportFactory(Action onCreateServerStream) : IWorkerTransportFactory
    {
        public async Task<IWorkerTransportSession> CreateServerStreamAsync(string pipeName, CancellationToken ct = default)
        {
            onCreateServerStream();
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException("Unreachable after infinite delay cancellation.");
        }
    }

    private sealed class TestCustomStream(byte[] data, long initialPosition = 0) : Stream
    {
        private readonly byte[] _data = data;
        private long _position = initialPosition;
        private readonly bool _trackingEnabled = true;

        public bool VirtualMemberAccessed { get; private set; }

        public bool IsDisposed { get; private set; }

        public long PositionDirect => _position;

        private void RecordAccess()
        {
            if (_trackingEnabled)
            {
                VirtualMemberAccessed = true;
            }
        }

        public override bool CanRead { get { RecordAccess(); return true; } }
        public override bool CanSeek { get { RecordAccess(); return true; } }
        public override bool CanWrite { get { RecordAccess(); return false; } }
        public override long Length { get { RecordAccess(); return _data.Length; } }
        public override long Position
        {
            get { RecordAccess(); return _position; }
            set { RecordAccess(); _position = value; }
        }

        public override void Flush() { RecordAccess(); }
        public override Task FlushAsync(CancellationToken cancellationToken) { RecordAccess(); return Task.CompletedTask; }
        public override int Read(byte[] buffer, int offset, int count) { RecordAccess(); return 0; }
        public override int Read(Span<byte> buffer) { RecordAccess(); return 0; }
        public override int ReadByte() { RecordAccess(); return -1; }
        public override void Write(ReadOnlySpan<byte> buffer) { RecordAccess(); }
        public override void WriteByte(byte value) { RecordAccess(); }
        public override void CopyTo(Stream destination, int bufferSize) { RecordAccess(); }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) { RecordAccess(); return Task.FromResult(0); }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) { RecordAccess(); return ValueTask.FromResult(0); }
        public override long Seek(long offset, SeekOrigin origin) { RecordAccess(); return 0; }
        public override void SetLength(long value) { RecordAccess(); }
        public override void Write(byte[] buffer, int offset, int count) { RecordAccess(); }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) { RecordAccess(); return Task.CompletedTask; }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) { RecordAccess(); return ValueTask.CompletedTask; }
        public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken) { RecordAccess(); return Task.CompletedTask; }

        protected override void Dispose(bool disposing)
        {
            RecordAccess();
            if (disposing)
            {
                IsDisposed = true;
            }
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            RecordAccess();
            await base.DisposeAsync();
        }
    }

    private sealed class TestMemoryStreamSubclass : MemoryStream
    {
        private readonly bool _trackingEnabled;

        public TestMemoryStreamSubclass(byte[] buffer, int initialPosition = 0) : base(buffer)
        {
            if (initialPosition > 0)
            {
                base.Position = initialPosition;
            }
            _trackingEnabled = true;
        }

        public bool VirtualMemberAccessed { get; private set; }

        public bool IsDisposed { get; private set; }

        /// <summary>
        /// Reads the actual underlying base.Position without recording virtual access,
        /// providing a true oracle to verify that the underlying stream position was not rewound.
        /// </summary>
        public long ActualUnderlyingPosition => base.Position;

        private void RecordAccess()
        {
            if (_trackingEnabled)
            {
                VirtualMemberAccessed = true;
            }
        }

        public override bool CanRead { get { RecordAccess(); return base.CanRead; } }
        public override bool CanSeek { get { RecordAccess(); return base.CanSeek; } }
        public override bool CanWrite { get { RecordAccess(); return base.CanWrite; } }
        public override long Length { get { RecordAccess(); return base.Length; } }
        public override long Position
        {
            get { RecordAccess(); return base.Position; }
            set { RecordAccess(); base.Position = value; }
        }

        public override int Read(byte[] buffer, int offset, int count) { RecordAccess(); return base.Read(buffer, offset, count); }
        public override int Read(Span<byte> buffer) { RecordAccess(); return base.Read(buffer); }
        public override int ReadByte() { RecordAccess(); return base.ReadByte(); }
        public override void Write(ReadOnlySpan<byte> buffer) { RecordAccess(); base.Write(buffer); }
        public override void WriteByte(byte value) { RecordAccess(); base.WriteByte(value); }
        public override void CopyTo(Stream destination, int bufferSize) { RecordAccess(); base.CopyTo(destination, bufferSize); }
        public override byte[] GetBuffer() { RecordAccess(); return base.GetBuffer(); }
        public override bool TryGetBuffer(out ArraySegment<byte> buffer) { RecordAccess(); return base.TryGetBuffer(out buffer); }
        public override byte[] ToArray() { RecordAccess(); return base.ToArray(); }
        public override void WriteTo(Stream stream) { RecordAccess(); base.WriteTo(stream); }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) { RecordAccess(); return base.ReadAsync(buffer, offset, count, cancellationToken); }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) { RecordAccess(); return base.ReadAsync(buffer, cancellationToken); }
        public override long Seek(long offset, SeekOrigin origin) { RecordAccess(); return base.Seek(offset, origin); }
        public override void Flush() { RecordAccess(); base.Flush(); }
        public override Task FlushAsync(CancellationToken cancellationToken) { RecordAccess(); return base.FlushAsync(cancellationToken); }
        public override void SetLength(long value) { RecordAccess(); base.SetLength(value); }
        public override void Write(byte[] buffer, int offset, int count) { RecordAccess(); base.Write(buffer, offset, count); }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) { RecordAccess(); return base.WriteAsync(buffer, offset, count, cancellationToken); }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) { RecordAccess(); return base.WriteAsync(buffer, cancellationToken); }
        public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken) { RecordAccess(); return base.CopyToAsync(destination, bufferSize, cancellationToken); }

        protected override void Dispose(bool disposing)
        {
            RecordAccess();
            if (disposing)
            {
                IsDisposed = true;
            }
            base.Dispose(disposing);
        }

        public override ValueTask DisposeAsync()
        {
            RecordAccess();
            return base.DisposeAsync();
        }
    }

    #endregion
}
