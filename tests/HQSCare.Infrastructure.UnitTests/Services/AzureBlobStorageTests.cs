using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Azure;
using Azure.Core;
using Azure.Core.Pipeline;
using Azure.Storage.Blobs;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Infrastructure.Services;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Services;

/// <summary>
/// Unit tests for <see cref="AzureBlobStorage"/> verifying <see cref="IFileStorage"/> create-only semantics
/// via <c>IfNoneMatch = ETag.All</c>, 409 <c>BlobAlreadyExists</c> to <see cref="IOException"/> translation,
/// 404 <c>BlobNotFound</c> separation, non-missing storage outage preservation for 503 <c>Storage.BlobUnavailable</c>,
/// path containment, idempotent delete, and fail-closed <see cref="StorageTerminationResult.Ambiguous"/> fencing.
/// SPEC §3.2 PHOTO-04..06, §3.3 ERR-26, §5.2 DATA-06, §5.3 OPS-01.
/// </summary>
[TestFixture]
public class AzureBlobStorageTests
{
    private static readonly Uri DefaultServiceUri = new("https://hqscaretest.blob.core.windows.net/care-photos");
    private static readonly DateTimeOffset FixedTimestamp = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
    private static readonly byte[] SampleJpegBytes = [0xFF, 0xD8, 0xFF, 0xE0, 0x01, 0x02, 0x03, 0x04];

    private static AzureBlobStorage CreateStorage(
        Func<CapturedRequest, MockHttpResponse> handler,
        out MockHttpPipelineTransport transport)
    {
        transport = new MockHttpPipelineTransport(handler);
        var clientOptions = new BlobClientOptions
        {
            Transport = transport,
            Retry = { MaxRetries = 0 }
        };
        var containerClient = new BlobContainerClient(DefaultServiceUri, clientOptions);
        return new AzureBlobStorage(containerClient);
    }

    private static MockHttpResponse CreateXmlErrorResponse(int statusCode, string errorCode, string message)
    {
        var xml = $"<?xml version=\"1.0\" encoding=\"utf-8\"?><Error><Code>{errorCode}</Code><Message>{message}</Message></Error>";
        var response = new MockHttpResponse(statusCode, Encoding.UTF8.GetBytes(xml));
        response.AddHeader("Content-Type", "application/xml");
        response.AddHeader("x-ms-error-code", errorCode);
        response.AddHeader("x-ms-request-id", "test-request-id");
        return response;
    }

    private static MockHttpResponse CreateSuccessHeadersResponse(int statusCode, byte[]? body = null, string? contentType = null)
    {
        var response = new MockHttpResponse(statusCode, body);
        response.AddHeader("ETag", "\"0x8DC000000000001\"");
        response.AddHeader("Last-Modified", FixedTimestamp.ToString("R", CultureInfo.InvariantCulture));
        response.AddHeader("x-ms-request-id", "test-request-id");
        response.AddHeader("x-ms-version", "2025-01-05");
        if (body != null)
        {
            response.AddHeader("Content-Length", body.Length.ToString(CultureInfo.InvariantCulture));
            response.AddHeader("Accept-Ranges", "bytes");
        }

        if (!string.IsNullOrEmpty(contentType))
        {
            response.AddHeader("Content-Type", contentType);
        }

        return response;
    }

    [Test]
    public async Task UploadAsync_WithValidStreamAndKey_ShouldEnforceIfNoneMatchAllAndContentTypeAndReturnKey()
    {
        // Arrange
        var taskId = Guid.NewGuid();
        var attemptKey = Guid.NewGuid();
        var photoId = Guid.NewGuid();
        var storageKey = $"care-tasks/{taskId:N}/{attemptKey:N}/{photoId:N}.jpg";

        var storage = CreateStorage(req =>
        {
            Assert.That(req.Method, Is.EqualTo(RequestMethod.Put));
            return CreateSuccessHeadersResponse(201);
        }, out var transport);

        using var stream = new MemoryStream(SampleJpegBytes);

        // Act
        var returnedKey = await storage.UploadAsync(stream, storageKey, "image/jpeg", CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(returnedKey, Is.EqualTo(storageKey));
            Assert.That(transport.CapturedRequests, Has.Count.EqualTo(1));
            var captured = transport.CapturedRequests[0];
            Assert.That(captured.Uri, Does.Contain(storageKey));
            Assert.That(captured.Headers.TryGetValue("If-None-Match", out var ifNoneMatch), Is.True,
                "AzureBlobStorage create-only upload must send Conditions = IfNoneMatch.All ('*').");
            Assert.That(ifNoneMatch, Is.EqualTo("*"));
            Assert.That(
                captured.Headers.TryGetValue("x-ms-blob-content-type", out var blobContentType) && blobContentType == "image/jpeg",
                Is.True,
                "AzureBlobStorage upload must persist MIME content type on blob headers.");
            Assert.That(captured.Body, Is.EqualTo(SampleJpegBytes));
        });
    }

    [Test]
    public void UploadAsync_WhenBlobAlreadyExists409_ShouldThrowIOException_RejectingOverwrite()
    {
        // Arrange
        var storageKey = $"care-tasks/{Guid.NewGuid():N}/{Guid.NewGuid():N}/{Guid.NewGuid():N}.jpg";
        var storage = CreateStorage(
            _ => CreateXmlErrorResponse(409, "BlobAlreadyExists", "The specified blob already exists."),
            out var transport);

        using var duplicateStream = new MemoryStream(SampleJpegBytes);

        // Act & Assert
        Assert.ThrowsAsync<IOException>(async () =>
        {
            await storage.UploadAsync(duplicateStream, storageKey, "image/jpeg", CancellationToken.None);
        });

        Assert.That(transport.CapturedRequests, Has.Count.EqualTo(1));
        Assert.That(transport.CapturedRequests[0].Headers.GetValueOrDefault("If-None-Match"), Is.EqualTo("*"));
    }

    [TestCase("../outside.jpg")]
    [TestCase("care-tasks/../../escape.jpg")]
    [TestCase("C:\\rooted\\photo.jpg")]
    [TestCase("C:drive.jpg")]
    [TestCase("")]
    [TestCase("   ")]
    public void UploadAsync_WhenStorageKeyInvalidOrTraversal_ShouldThrowArgumentExceptionWithoutCallingAzure(string invalidKey)
    {
        // Arrange
        var storage = CreateStorage(_ => CreateSuccessHeadersResponse(201), out var transport);
        using var stream = new MemoryStream(SampleJpegBytes);

        // Act & Assert
        Assert.ThrowsAsync<ArgumentException>(async () =>
        {
            await storage.UploadAsync(stream, invalidKey, "image/jpeg", CancellationToken.None);
        });

        Assert.That(transport.CapturedRequests, Is.Empty,
            "Invalid or traversal keys must fail validation before hitting Azure SDK transport.");
    }

    [Test]
    public void UploadAsync_WhenStorageServiceUnavailable503_ShouldNotThrowFileNotFound()
    {
        // Arrange
        var storageKey = $"care-tasks/{Guid.NewGuid():N}/{Guid.NewGuid():N}/photo.jpg";
        var storage = CreateStorage(
            _ => CreateXmlErrorResponse(503, "ServerBusy", "The server is busy."),
            out _);

        using var stream = new MemoryStream(SampleJpegBytes);

        // Act & Assert
        var ex = Assert.CatchAsync<Exception>(async () =>
        {
            await storage.UploadAsync(stream, storageKey, "image/jpeg", CancellationToken.None);
        });

        Assert.That(ex, Is.Not.Null);
        Assert.That(ex, Is.Not.InstanceOf<FileNotFoundException>());
        Assert.That(ex is RequestFailedException or IOException, Is.True,
            "503 storage outage must propagate RequestFailedException/IOException for ERR-26 503 mapping.");
    }

    [Test]
    public async Task OpenReadAsync_WhenBlobExists_ShouldReturnReadableStreamWithExactBytes()
    {
        // Arrange
        var storageKey = $"care-tasks/{Guid.NewGuid():N}/{Guid.NewGuid():N}/photo.jpg";
        var storage = CreateStorage(_ => CreateSuccessHeadersResponse(200, SampleJpegBytes, "image/jpeg"), out _);

        // Act
        await using var readStream = await storage.OpenReadAsync(storageKey, CancellationToken.None);

        // Assert
        Assert.That(readStream, Is.Not.Null);
        Assert.That(readStream.CanRead, Is.True);
        using var buffer = new MemoryStream();
        await readStream.CopyToAsync(buffer);
        Assert.That(buffer.ToArray(), Is.EqualTo(SampleJpegBytes));
    }

    [Test]
    public void OpenReadAsync_WhenBlobMissing404_ShouldThrowFileNotFoundException()
    {
        // Arrange
        var storageKey = $"care-tasks/{Guid.NewGuid():N}/{Guid.NewGuid():N}/missing.jpg";
        var storage = CreateStorage(
            _ => CreateXmlErrorResponse(404, "BlobNotFound", "The specified blob does not exist."),
            out _);

        // Act & Assert
        Assert.ThrowsAsync<FileNotFoundException>(async () =>
        {
            await storage.OpenReadAsync(storageKey, CancellationToken.None);
        });
    }

    [Test]
    public void OpenReadAsync_WhenStorageServiceUnavailable503_ShouldThrowNonMissingError()
    {
        // Arrange
        var storageKey = $"care-tasks/{Guid.NewGuid():N}/{Guid.NewGuid():N}/photo.jpg";
        var storage = CreateStorage(
            _ => CreateXmlErrorResponse(503, "ServerBusy", "Service unavailable."),
            out _);

        // Act & Assert
        var ex = Assert.CatchAsync<Exception>(async () =>
        {
            await storage.OpenReadAsync(storageKey, CancellationToken.None);
        });

        Assert.That(ex, Is.Not.Null);
        Assert.That(ex, Is.Not.InstanceOf<FileNotFoundException>(),
            "Infrastructure 503 outage must NOT be swallowed or misclassified as FileNotFoundException.");
    }

    [Test]
    public void OpenReadAsync_WhenNetworkIOExceptionOccurs_ShouldNotThrowFileNotFound()
    {
        // Arrange
        var storageKey = $"care-tasks/{Guid.NewGuid():N}/{Guid.NewGuid():N}/photo.jpg";
        var storage = CreateStorage(
            _ => throw new HttpRequestException("Simulated network connection reset."),
            out _);

        // Act & Assert
        var ex = Assert.CatchAsync<Exception>(async () =>
        {
            await storage.OpenReadAsync(storageKey, CancellationToken.None);
        });

        Assert.That(ex, Is.Not.Null);
        Assert.That(ex, Is.Not.InstanceOf<FileNotFoundException>(),
            "Network failure must never be disguised as missing blob.");
    }

    [Test]
    public async Task ExistsAsync_ShouldReturnTrueWhenBlobPresent_AndFalseWhenMissing404()
    {
        // Arrange
        var existingKey = $"care-tasks/{Guid.NewGuid():N}/exists.jpg";
        var missingKey = $"care-tasks/{Guid.NewGuid():N}/missing.jpg";

        var storage = CreateStorage(req =>
        {
            return req.Uri.Contains("exists.jpg", StringComparison.Ordinal)
                ? CreateSuccessHeadersResponse(200, [], "image/jpeg")
                : CreateXmlErrorResponse(404, "BlobNotFound", "The specified blob does not exist.");
        }, out _);

        // Act
        var exists = await storage.ExistsAsync(existingKey, CancellationToken.None);
        var missing = await storage.ExistsAsync(missingKey, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(exists, Is.True);
            Assert.That(missing, Is.False);
        });
    }

    [Test]
    public void ExistsAsync_WhenStorageServiceUnavailable503_ShouldThrowInsteadOfReturningFalse()
    {
        // Arrange
        var storageKey = $"care-tasks/{Guid.NewGuid():N}/photo.jpg";
        var storage = CreateStorage(
            _ => CreateXmlErrorResponse(503, "ServerBusy", "Service unavailable."),
            out _);

        // Act & Assert: ExistsAsync must NOT return false on 503 so Complete maps ERR-26 (503) instead of ERR-17 (400)
        var ex = Assert.CatchAsync<Exception>(async () =>
        {
            await storage.ExistsAsync(storageKey, CancellationToken.None);
        });

        Assert.That(ex, Is.Not.Null);
        Assert.That(ex, Is.Not.InstanceOf<FileNotFoundException>());
    }

    [Test]
    public async Task DeleteIfExistsAsync_WhenCalledSequentially_ShouldReturnTrueOn202AndFalseOn404()
    {
        // Arrange
        var storageKey = $"care-tasks/{Guid.NewGuid():N}/to-delete.jpg";
        var callCount = 0;

        var storage = CreateStorage(req =>
        {
            Assert.That(req.Method, Is.EqualTo(RequestMethod.Delete));
            callCount++;
            return callCount == 1
                ? CreateSuccessHeadersResponse(202)
                : CreateXmlErrorResponse(404, "BlobNotFound", "The specified blob does not exist.");
        }, out _);

        // Act
        var firstDelete = await storage.DeleteIfExistsAsync(storageKey, CancellationToken.None);
        var secondDelete = await storage.DeleteIfExistsAsync(storageKey, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(firstDelete, Is.True);
            Assert.That(secondDelete, Is.False);
        });
    }

    [Test]
    public void DeleteIfExistsAsync_WhenStorageServiceUnavailable503_ShouldThrowInsteadOfReturningFalse()
    {
        // Arrange
        var storageKey = $"care-tasks/{Guid.NewGuid():N}/photo.jpg";
        var storage = CreateStorage(
            _ => CreateXmlErrorResponse(503, "ServerBusy", "Service unavailable."),
            out _);

        // Act & Assert
        var ex = Assert.CatchAsync<Exception>(async () =>
        {
            await storage.DeleteIfExistsAsync(storageKey, CancellationToken.None);
        });

        Assert.That(ex, Is.Not.Null);
    }

    [Test]
    public async Task TerminateAndFenceWriterAsync_ForAzureBlobStorage_MustAlwaysReturnAmbiguous_FailClosed()
    {
        // Arrange
        var storageKey = $"care-tasks/{Guid.NewGuid():N}/{Guid.NewGuid():N}/photo.jpg";
        var attemptKey = Guid.NewGuid();
        var storage = CreateStorage(
            _ => throw new InvalidOperationException("TerminateAndFenceWriterAsync must not issue unapproved physical deletes or fake ACKs."),
            out var transport);

        // Act
        var terminationResult = await storage.TerminateAndFenceWriterAsync(storageKey, attemptKey, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(terminationResult, Is.EqualTo(StorageTerminationResult.Ambiguous),
                "AzureBlobStorage cannot abort in-flight sockets; must always fail-closed with Ambiguous (SPEC §5.2 DATA-06).");
            Assert.That(transport.CapturedRequests, Is.Empty,
                "Fail-closed termination fence must not delete blobs or release leases prematurely.");
        });
    }

    [Test]
    public void Constructor_WhenOptionsInvalid_ShouldThrowArgumentException()
    {
        var invalidOptions = Microsoft.Extensions.Options.Options.Create(new AzureBlobStorageOptions
        {
            ServiceUri = "",
            ContainerName = ""
        });

        Assert.Throws<ArgumentException>(() =>
        {
            _ = new AzureBlobStorage(invalidOptions);
        });
    }

    private sealed record CapturedRequest(
        RequestMethod Method,
        string Uri,
        Dictionary<string, string> Headers,
        byte[] Body);

    private sealed class MockHttpPipelineTransport(Func<CapturedRequest, MockHttpResponse> handler)
        : HttpPipelineTransport
    {
        public List<CapturedRequest> CapturedRequests { get; } = [];

        public override Request CreateRequest() => new MockHttpRequest();

        public override void Process(HttpMessage message)
        {
            byte[] body = [];
            if (message.Request.Content is { } content)
            {
                using var ms = new MemoryStream();
                content.WriteTo(ms, message.CancellationToken);
                body = ms.ToArray();
            }

            var captured = Capture(message.Request, body);
            CapturedRequests.Add(captured);
            message.Response = handler(captured);
        }

        public override async ValueTask ProcessAsync(HttpMessage message)
        {
            byte[] body = [];
            if (message.Request.Content is { } content)
            {
                using var ms = new MemoryStream();
                await content.WriteToAsync(ms, message.CancellationToken);
                body = ms.ToArray();
            }

            var captured = Capture(message.Request, body);
            CapturedRequests.Add(captured);
            message.Response = handler(captured);
        }

        private static CapturedRequest Capture(Request request, byte[] body)
        {
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var header in request.Headers)
            {
                headers[header.Name] = header.Value;
            }

            return new CapturedRequest(request.Method, request.Uri.ToString(), headers, body);
        }
    }

    private sealed class MockHttpRequest : Request
    {
        private readonly Dictionary<string, List<string>> _headers = new(StringComparer.OrdinalIgnoreCase);

        public override string ClientRequestId { get; set; } = Guid.NewGuid().ToString("N");

        public override void Dispose()
        {
        }

        protected override void AddHeader(string name, string value)
        {
            if (!_headers.TryGetValue(name, out var values))
            {
                values = [];
                _headers[name] = values;
            }

            values.Add(value);
        }

        protected override void SetHeader(string name, string value)
        {
            _headers[name] = [value];
        }

        protected override bool TryGetHeader(string name, [NotNullWhen(true)] out string? value)
        {
            if (_headers.TryGetValue(name, out var values) && values.Count > 0)
            {
                value = string.Join(",", values);
                return true;
            }

            value = null;
            return false;
        }

        protected override bool TryGetHeaderValues(string name, [NotNullWhen(true)] out IEnumerable<string>? values)
        {
            if (_headers.TryGetValue(name, out var list))
            {
                values = list;
                return true;
            }

            values = null;
            return false;
        }

        protected override bool ContainsHeader(string name) => _headers.ContainsKey(name);

        protected override bool RemoveHeader(string name) => _headers.Remove(name);

        protected override IEnumerable<HttpHeader> EnumerateHeaders() =>
            _headers.Select(kvp => new HttpHeader(kvp.Key, string.Join(",", kvp.Value)));
    }

    private sealed class MockHttpResponse(int status, byte[]? bodyBytes = null) : Response
    {
        private readonly Dictionary<string, List<string>> _headers = new(StringComparer.OrdinalIgnoreCase);

        public override int Status { get; } = status;

        public override string ReasonPhrase => Status.ToString(CultureInfo.InvariantCulture);

        public override Stream? ContentStream { get; set; } =
            bodyBytes is null ? null : new MemoryStream(bodyBytes, writable: false);

        public override string ClientRequestId { get; set; } = string.Empty;

        public void AddHeader(string name, string value)
        {
            if (!_headers.TryGetValue(name, out var values))
            {
                values = [];
                _headers[name] = values;
            }

            values.Add(value);
        }

        public override void Dispose()
        {
            ContentStream?.Dispose();
        }

        protected override bool TryGetHeader(string name, [NotNullWhen(true)] out string? value)
        {
            if (_headers.TryGetValue(name, out var values) && values.Count > 0)
            {
                value = string.Join(",", values);
                return true;
            }

            value = null;
            return false;
        }

        protected override bool TryGetHeaderValues(string name, [NotNullWhen(true)] out IEnumerable<string>? values)
        {
            if (_headers.TryGetValue(name, out var list))
            {
                values = list;
                return true;
            }

            values = null;
            return false;
        }

        protected override bool ContainsHeader(string name) => _headers.ContainsKey(name);

        protected override IEnumerable<HttpHeader> EnumerateHeaders() =>
            _headers.Select(kvp => new HttpHeader(kvp.Key, string.Join(",", kvp.Value)));
    }
}
