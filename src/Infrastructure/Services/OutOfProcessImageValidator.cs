using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Services;

/// <summary>
/// Abstraction for creating IPC transport server streams to communicate with decoder worker micro-processes.
/// </summary>
public interface IWorkerTransportFactory
{
    /// <summary>
    /// Creates and connects a server-side transport session listening on the specified pipe name.
    /// </summary>
    Task<IWorkerTransportSession> CreateServerStreamAsync(string pipeName, CancellationToken ct = default);
}

/// <summary>
/// Abstraction for reading from and writing to a decoder worker transport session.
/// </summary>
public interface IWorkerTransportSession : IAsyncDisposable
{
    /// <summary>
    /// Writes data to the transport session.
    /// </summary>
    Task WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default);

    /// <summary>
    /// Reads data from the transport session.
    /// </summary>
    Task<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default);

    /// <summary>
    /// Aborts the underlying transport session upon framing or protocol violation.
    /// </summary>
    void Abort();
}

/// <summary>
/// Production implementation of <see cref="IWorkerTransportFactory"/> using local <see cref="NamedPipeServerStream"/>.
/// </summary>
public sealed class DefaultWorkerTransportFactory : IWorkerTransportFactory
{
    public async Task<IWorkerTransportSession> CreateServerStreamAsync(string pipeName, CancellationToken ct = default)
    {
        var pipeServer = new NamedPipeServerStream(
            pipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous);

        try
        {
            await pipeServer.WaitForConnectionAsync(ct);
            return new NamedPipeWorkerTransportSession(pipeServer);
        }
        catch
        {
            await pipeServer.DisposeAsync();
            throw;
        }
    }

    private sealed class NamedPipeWorkerTransportSession(NamedPipeServerStream pipeServer) : IWorkerTransportSession
    {
        public Task WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default) =>
            pipeServer.WriteAsync(buffer, ct).AsTask();

        public Task<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) =>
            pipeServer.ReadAsync(buffer, ct).AsTask();

        public void Abort()
        {
            try
            {
                if (pipeServer.IsConnected)
                {
                    pipeServer.Disconnect();
                }
            }
            catch
            {
                // Best effort abort
            }
        }

        public async ValueTask DisposeAsync()
        {
            await pipeServer.DisposeAsync();
        }
    }
}

/// <summary>
/// Implements <see cref="IImageValidator"/> by delegating preflight inspection and raster decoding
/// to an out-of-process worker supervised via <see cref="DecoderWorkerPool"/>.
/// Preserves caller stream ownership and position, enforces strict 4096-byte IPC framing,
/// READY handshake protocol, and response semantic consistency guards.
/// </summary>
public sealed class OutOfProcessImageValidator(
    DecoderWorkerPool pool,
    IWorkerTransportFactory transportFactory,
    IOptions<DecoderWorkerOptions> options,
    ILogger<OutOfProcessImageValidator> logger,
    TimeProvider timeProvider) : IImageValidator
{
    private static readonly HashSet<string> AllowedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg",
        "image/png",
        "image/webp"
    };

    public async Task<Result<ImageValidationResult>> ValidateAsync(
        Stream imageStream,
        string declaredContentType,
        CancellationToken ct = default)
    {
        // Exact Type Guard at line 1: strictly enforce typeof(MemoryStream) before accessing any virtual members or rewind
        if (imageStream == null || imageStream.GetType() != typeof(MemoryStream))
        {
            return Result.Failure<ImageValidationResult>(CareTaskErrors.PhotoAttachment.InvalidImageEnvelope);
        }

        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var memoryStream = (MemoryStream)imageStream;
        var callbackStarted = false;
        var streamAccessCompleted = false;
        var streamAccessTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            memoryStream.Position = 0;
            var streamLength = memoryStream.Length;

            // Ceiling: must be positive and <= 10 MiB (10 * 1024 * 1024)
            const int maxAllowedBytes = 10 * 1024 * 1024;
            if (streamLength <= 0 || streamLength > maxAllowedBytes)
            {
                return Result.Failure<ImageValidationResult>(CareTaskErrors.PhotoAttachment.InvalidImageEnvelope);
            }

            var declaredLength = (int)streamLength;

            return await pool.ExecuteAsync<ImageValidationResult>(async (processHandle, stream, slotCt) =>
            {
                callbackStarted = true;
                // Extract pipe name from process arguments
                var pipeName = "hqscare-pipe";
                var args = processHandle.Arguments ?? string.Empty;
                var tokens = args.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length > 0)
                {
                    pipeName = tokens[^1];
                }

                IWorkerTransportSession? transport = null;
                try
                {
                    using (var connectCts = CancellationTokenSource.CreateLinkedTokenSource(slotCt))
                    {
                        var exitedBeforeConnect = 0;
                        using (processHandle.RegisterExitCallback(() =>
                        {
                            Interlocked.Exchange(ref exitedBeforeConnect, 1);
                            try { connectCts.Cancel(); } catch { }
                        }))
                        {
                            try
                            {
                                transport = await transportFactory.CreateServerStreamAsync(pipeName, connectCts.Token);
                            }
                            catch (OperationCanceledException) when (!slotCt.IsCancellationRequested && Volatile.Read(ref exitedBeforeConnect) == 1)
                            {
                                logger.LogWarning("Worker process exited prematurely before connecting IPC pipe.");
                                return Result.Failure<ImageValidationResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
                            }
                        }
                    }

                    // Coordinated Transport Abort: When slotCt triggers, immediately abort the transport
                    using var slotRegistration = slotCt.Register(() =>
                    {
                        try { transport.Abort(); } catch { }
                    });

                    // Step 1: Handshake Gate - Consume 1-byte READY signal (0x01)
                    var readyBuffer = new byte[1];
                    var readyRead = await transport.ReadAsync(readyBuffer, slotCt);
                    if (readyRead < 1 || readyBuffer[0] != 0x01)
                    {
                        slotCt.ThrowIfCancellationRequested();
                        transport.Abort();
                        logger.LogWarning("Worker did not provide valid READY signal (0x01).");
                        return Result.Failure<ImageValidationResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
                    }

                    // Step 2: Transmit Image Payload with 4-byte LittleEndian length prefix
                    var lengthBuffer = new byte[4];
                    BinaryPrimitives.WriteInt32LittleEndian(lengthBuffer, declaredLength);
                    await transport.WriteAsync(lengthBuffer, slotCt);

                    var buffer = new byte[8192];
                    var bytesRemaining = declaredLength;
                    while (bytesRemaining > 0)
                    {
                        slotCt.ThrowIfCancellationRequested();
                        var toRead = Math.Min(buffer.Length, bytesRemaining);
                        var read = await imageStream.ReadAsync(buffer.AsMemory(0, toRead), slotCt);
                        if (read == 0)
                        {
                            // Premature EOF in input stream while transmitting payload
                            transport.Abort();
                            logger.LogWarning("Premature EOF in input stream while transmitting payload ({Remaining} bytes missing).", bytesRemaining);
                            return Result.Failure<ImageValidationResult>(CareTaskErrors.PhotoAttachment.InvalidImageEnvelope);
                        }
                        await transport.WriteAsync(buffer.AsMemory(0, read), slotCt);
                        bytesRemaining -= read;
                    }

                    // Step 3: Read 4-byte LittleEndian Response Length
                    var respLenBuffer = new byte[4];
                    var respLenRead = await ReadExactAsync(transport, respLenBuffer, 4, slotCt);
                    if (respLenRead < 4)
                    {
                        slotCt.ThrowIfCancellationRequested();
                        transport.Abort();
                        return Result.Failure<ImageValidationResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
                    }

                    var responseDeclaredLength = BinaryPrimitives.ReadInt32LittleEndian(respLenBuffer);
                    if (responseDeclaredLength <= 0 || responseDeclaredLength > 4096)
                    {
                        // Framing violation ceiling: declared length > 4096 bytes
                        transport.Abort();
                        logger.LogWarning("Worker response declared length {Length} exceeds 4096-byte ceiling.", responseDeclaredLength);
                        return Result.Failure<ImageValidationResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
                    }

                    // Step 4: Read Exact Response Bytes (stopping at responseDeclaredLength without extra reads)
                    var responsePayload = new byte[responseDeclaredLength];
                    var payloadRead = await ReadExactAsync(transport, responsePayload, responseDeclaredLength, slotCt);
                    if (payloadRead < responseDeclaredLength)
                    {
                        slotCt.ThrowIfCancellationRequested();
                        transport.Abort();
                        logger.LogWarning("Premature EOF encountered reading worker response ({Read} < {Declared}).", payloadRead, responseDeclaredLength);
                        return Result.Failure<ImageValidationResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
                    }

                    // Step 5: Strict Semantic Validation of Worker Response
                    return ParseAndValidateWorkerResponse(responsePayload, declaredLength);
                }
                catch
                {
                    try { transport?.Abort(); } catch { }
                    throw;
                }
                finally
                {
                    if (transport != null)
                    {
                        try { transport.Abort(); } catch { }
                        try { await transport.DisposeAsync(); } catch { }
                    }
                    streamAccessCompleted = true;
                    streamAccessTcs.TrySetResult();
                }
            }, imageStream, ct);
        }
        finally
        {
            // Coordinate stream access termination: ensure all background reads on imageStream stop before returning control
            if (callbackStarted && !streamAccessCompleted)
            {
                try
                {
                    await streamAccessTcs.Task;
                }
                catch
                {
                }
            }

            // Enforce caller stream ownership preservation & rewind strictly after stream access completed
            if (!callbackStarted || streamAccessCompleted)
            {
                try
                {
                    memoryStream.Position = 0;
                }
                catch
                {
                    // Best effort rewind
                }
            }
        }
    }

    private Result<ImageValidationResult> ParseAndValidateWorkerResponse(byte[] responseBytes, int originalByteLength)
    {
        try
        {
            using var doc = JsonDocument.Parse(responseBytes);
            var root = doc.RootElement;

            if (!root.TryGetProperty("success", out var successProp))
            {
                return Result.Failure<ImageValidationResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
            }

            var success = successProp.GetBoolean();
            if (success)
            {
                // Consistency check: success=true must NOT have an errorCode
                if (root.TryGetProperty("errorCode", out var errProp) && errProp.ValueKind != JsonValueKind.Null)
                {
                    return Result.Failure<ImageValidationResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
                }

                if (!root.TryGetProperty("width", out var widthProp) ||
                    !root.TryGetProperty("height", out var heightProp) ||
                    !root.TryGetProperty("mimeType", out var mimeProp))
                {
                    return Result.Failure<ImageValidationResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
                }

                var width = widthProp.GetInt32();
                var height = heightProp.GetInt32();
                var mimeType = mimeProp.GetString();

                // Semantic checks: width and height must be in range [1, 4096]
                if (width <= 0 || width > 4096 || height <= 0 || height > 4096)
                {
                    return Result.Failure<ImageValidationResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
                }

                // MimeType check: must be supported image mime type
                if (string.IsNullOrWhiteSpace(mimeType) || !AllowedMimeTypes.Contains(mimeType))
                {
                    return Result.Failure<ImageValidationResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
                }

                return Result.Success(new ImageValidationResult(width, height, mimeType, originalByteLength));
            }
            else
            {
                // Consistency check: success=false must have non-null errorCode
                if (!root.TryGetProperty("errorCode", out var errProp) ||
                    errProp.ValueKind != JsonValueKind.String)
                {
                    return Result.Failure<ImageValidationResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
                }

                var errorCode = errProp.GetString();
                if (string.IsNullOrWhiteSpace(errorCode))
                {
                    return Result.Failure<ImageValidationResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
                }

                // Error Code Allowlist Mapping
                var mappedError = errorCode switch
                {
                    "CareTask.PhotoAttachment.DimensionsExceeded" => CareTaskErrors.PhotoAttachment.DimensionsExceeded,
                    "CareTask.PhotoAttachment.AnimatedImagesNotAllowed" => CareTaskErrors.PhotoAttachment.AnimatedImagesNotAllowed,
                    "CareTask.PhotoAttachment.InvalidImageEnvelope" => CareTaskErrors.PhotoAttachment.InvalidImageEnvelope,
                    "CareTask.PhotoAttachment.DecodeFailed" => CareTaskErrors.PhotoAttachment.DecodeFailed,
                    "CareTask.PhotoAttachment.DecodeTimeout" => CareTaskErrors.PhotoAttachment.DecodeTimeout,
                    _ => CareTaskErrors.PhotoAttachment.DecodeFailed
                };

                return Result.Failure<ImageValidationResult>(mappedError);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to parse worker response JSON.");
            return Result.Failure<ImageValidationResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
        }
    }

    private static async Task<int> ReadExactAsync(IWorkerTransportSession transport, byte[] buffer, int count, CancellationToken ct)
    {
        var totalRead = 0;
        while (totalRead < count)
        {
            var read = await transport.ReadAsync(buffer.AsMemory(totalRead, count - totalRead), ct);
            if (read == 0)
            {
                break;
            }
            totalRead += read;
        }
        return totalRead;
    }
}
