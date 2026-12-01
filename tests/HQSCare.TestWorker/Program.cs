using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace HQSCare.TestWorker;

/// <summary>
/// Dummy test worker executable implementing IPC Named Pipe handshake and framing
/// with controllable simulation flags (--sleep, --crash, --hang-exit, --oversized-response, --inconsistent-response)
/// to stimulate supervisor timeout, memory limit, and quarantine without backdoors in production code.
/// </summary>
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var pipeName = "hqscare-test-pipe";
        var sleepMs = 0;
        var crash = false;
        var hangExit = false;
        var oversizedResponse = false;
        var inconsistentResponse = false;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg == "--sleep" && i + 1 < args.Length && int.TryParse(args[i + 1], out var ms))
            {
                sleepMs = ms;
                i++;
            }
            else if (arg == "--crash")
            {
                crash = true;
            }
            else if (arg == "--hang-exit")
            {
                hangExit = true;
            }
            else if (arg == "--oversized-response")
            {
                oversizedResponse = true;
            }
            else if (arg == "--inconsistent-response")
            {
                inconsistentResponse = true;
            }
            else if (arg == "--pipe" && i + 1 < args.Length)
            {
                pipeName = args[i + 1];
                i++;
            }
            else if (!arg.StartsWith("--", StringComparison.Ordinal) &&
                     !arg.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                pipeName = arg;
            }
        }

        // Simulate immediate crash before IPC
        if (crash)
        {
            Environment.Exit(139);
        }

        // Simulate startup delay / hang
        if (sleepMs > 0)
        {
            await Task.Delay(sleepMs);
        }

        try
        {
            using var pipeClient = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            using var connectCts = new CancellationTokenSource(TimeSpan.FromSeconds(5.0));
            await pipeClient.ConnectAsync(connectCts.Token);

            // Step 1: Send 1-byte READY signal (0x01)
            pipeClient.WriteByte(0x01);
            await pipeClient.FlushAsync();

            // Step 2: Read 4-byte LE payload length
            var lengthBuffer = new byte[4];
            var bytesRead = await ReadExactAsync(pipeClient, lengthBuffer, 4);
            if (bytesRead < 4)
            {
                return 2;
            }

            var payloadLength = BinaryPrimitives.ReadInt32LittleEndian(lengthBuffer);
            if (payloadLength > 10 * 1024 * 1024) // 10 MiB limit
            {
                return 3;
            }

            // Read payload bytes
            var payload = new byte[payloadLength];
            if (payloadLength > 0)
            {
                await ReadExactAsync(pipeClient, payload, payloadLength);
            }

            // Step 3: Build response
            byte[] responseBytes;
            int declaredLength;

            if (oversizedResponse)
            {
                declaredLength = 4097;
                responseBytes = Encoding.UTF8.GetBytes("{\"success\":true}");
            }
            else if (inconsistentResponse)
            {
                var json = JsonSerializer.Serialize(new
                {
                    success = true,
                    width = 0,
                    height = 0,
                    mimeType = "image/jpeg",
                    errorCode = (string?)null
                });
                responseBytes = Encoding.UTF8.GetBytes(json);
                declaredLength = responseBytes.Length;
            }
            else
            {
                var json = JsonSerializer.Serialize(new
                {
                    success = true,
                    width = 1920,
                    height = 1080,
                    mimeType = "image/jpeg",
                    errorCode = (string?)null
                });
                responseBytes = Encoding.UTF8.GetBytes(json);
                declaredLength = responseBytes.Length;
            }

            // Write 4-byte LE declared length
            var responseLenBuffer = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(responseLenBuffer, declaredLength);
            await pipeClient.WriteAsync(responseLenBuffer);
            await pipeClient.WriteAsync(responseBytes);
            await pipeClient.FlushAsync();
        }
        catch
        {
            return 4;
        }

        // Simulate hang on exit (refuses to terminate within 500ms reaper window)
        if (hangExit)
        {
            await Task.Delay(Timeout.Infinite);
        }

        // Clean single-request exit
        return 0;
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
