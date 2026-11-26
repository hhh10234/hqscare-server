using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text.Json;

namespace HQSCare.DecoderWorker;

/// <summary>
/// Entry point for out-of-process image decoder worker micro-process.
/// Operates on single-request-per-process lifecycle over local Named Pipe IPC.
/// </summary>
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (!Environment.Is64BitProcess)
        {
            return 99;
        }

        var pipeName = "hqscare-decoder-pipe";
        string? explicitPipe = null;
        string? positionalPipe = null;
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg == "--pipe" && i + 1 < args.Length)
            {
                explicitPipe = args[i + 1];
                break;
            }

            if (!arg.StartsWith("--", StringComparison.Ordinal) &&
                !arg.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                positionalPipe = arg;
            }
        }

        if (!string.IsNullOrWhiteSpace(explicitPipe))
        {
            pipeName = explicitPipe;
        }
        else if (!string.IsNullOrWhiteSpace(positionalPipe))
        {
            pipeName = positionalPipe;
        }

        try
        {
            using var pipeClient = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            using var connectCts = new CancellationTokenSource(TimeSpan.FromSeconds(5.0));
            await pipeClient.ConnectAsync(connectCts.Token);

            // Step 1: Handshake Gate - Send 1-byte READY signal (0x01)
            pipeClient.WriteByte(0x01);
            await pipeClient.FlushAsync();

            // Step 2: Read 4-byte LittleEndian image payload length
            var lengthBuffer = new byte[4];
            var bytesRead = await ReadExactAsync(pipeClient, lengthBuffer, 4);
            if (bytesRead < 4)
            {
                return 2;
            }

            var payloadLength = BinaryPrimitives.ReadInt32LittleEndian(lengthBuffer);
            if (payloadLength <= 0 || payloadLength > 10 * 1024 * 1024) // 10 MiB upper bound
            {
                return 3;
            }

            // Step 3: Read image payload into memory stream
            using var memoryStream = new MemoryStream(payloadLength);
            var buffer = new byte[8192];
            var remaining = payloadLength;
            while (remaining > 0)
            {
                var toRead = Math.Min(buffer.Length, remaining);
                var read = await pipeClient.ReadAsync(buffer.AsMemory(0, toRead));
                if (read == 0)
                {
                    return 4;
                }
                await memoryStream.WriteAsync(buffer.AsMemory(0, read));
                remaining -= read;
            }
            memoryStream.Position = 0;

            // Step 4: Perform preflight & raster decoding
            using var decodeCts = new CancellationTokenSource(TimeSpan.FromSeconds(1.5));
            var decodeResult = await ImageDecoder.DecodeAsync(memoryStream, decodeCts.Token);

            // Step 5: Serialize JSON response (bounded to <= 4096 bytes)
            var responseObj = new
            {
                success = decodeResult.Success,
                width = decodeResult.Width,
                height = decodeResult.Height,
                mimeType = decodeResult.MimeType,
                errorCode = decodeResult.ErrorCode
            };

            var jsonBytes = JsonSerializer.SerializeToUtf8Bytes(responseObj);
            if (jsonBytes.Length > 4096)
            {
                var fallbackObj = new
                {
                    success = false,
                    width = 0,
                    height = 0,
                    mimeType = (string?)null,
                    errorCode = "CareTask.PhotoAttachment.DecodeFailed"
                };
                jsonBytes = JsonSerializer.SerializeToUtf8Bytes(fallbackObj);
            }

            var responseLengthBuffer = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(responseLengthBuffer, jsonBytes.Length);
            await pipeClient.WriteAsync(responseLengthBuffer);
            await pipeClient.WriteAsync(jsonBytes);
            await pipeClient.FlushAsync();

            return decodeResult.Success ? 0 : 1;
        }
        catch
        {
            return 5;
        }
    }

    private static async Task<int> ReadExactAsync(Stream stream, byte[] buffer, int count)
    {
        var totalRead = 0;
        while (totalRead < count)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(totalRead, count - totalRead));
            if (read == 0)
            {
                break;
            }
            totalRead += read;
        }
        return totalRead;
    }
}
