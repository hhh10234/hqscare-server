using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Azure;
using Azure.Core;
using Azure.Core.Pipeline;
using Azure.ResourceManager;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Services;
using HQSCare.Infrastructure.UnitTests.Harness;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Services;

/// <summary>
/// Unit tests for <see cref="AzureStorageTelemetryService"/> verifying Azure Monitor <c>UsedCapacity</c>
/// metric ingestion under <c>Microsoft.Storage/storageAccounts</c>, real datapoint <c>TimeStamp</c> capture
/// into <see cref="StorageVolumeAccounting.LastObservedMetricTimestamp"/> (distinct from poll time),
/// and fail-closed admission gating (<see cref="StorageErrors.CapacityUnknownOrExceeded"/>) when telemetry
/// is null, stale (&gt; 2h), or at/above <c>MaxPhysicalThresholdBytes</c>.
/// SPEC §3.3 ERR-24, §5.3 OPS-02, IT-EXV-038.
/// </summary>
[TestFixture]
public class AzureStorageTelemetryServiceTests
{
    private const string SubscriptionId = "11111111-2222-3333-4444-555555555555";
    private const string ResourceGroup = "rg-hqscare-prod";
    private const string StorageAccount = "sthqscarephotos";
    private const long TenGiB = 10L * 1024 * 1024 * 1024;
    private const long NineGiB = 9L * 1024 * 1024 * 1024;

    private ControllableTimeProvider _timeProvider = null!;

    [SetUp]
    public void SetUp()
    {
        _timeProvider = new ControllableTimeProvider(new DateTimeOffset(2026, 11, 25, 16, 0, 0, TimeSpan.Zero));
    }

    private AzureStorageTelemetryService CreateService(
        Func<CapturedMonitorRequest, MockHttpResponse> handler,
        out MockArmTransport transport,
        long maxPhysicalThresholdBytes = NineGiB)
    {
        transport = new MockArmTransport(handler);
        var armOptions = new ArmClientOptions
        {
            Transport = transport,
            Retry = { MaxRetries = 0 }
        };
        var armClient = new ArmClient(new StaticTokenCredential(_timeProvider), SubscriptionId, armOptions);
        var telemetryOptions = Microsoft.Extensions.Options.Options.Create(new AzureStorageTelemetryOptions
        {
            SubscriptionId = SubscriptionId,
            ResourceGroupName = ResourceGroup,
            StorageAccountName = StorageAccount,
            MaxPhysicalThresholdBytes = maxPhysicalThresholdBytes,
            StalenessTolerance = TimeSpan.FromHours(2)
        });

        return new AzureStorageTelemetryService(
            armClient,
            telemetryOptions,
            _timeProvider,
            NullLogger<AzureStorageTelemetryService>.Instance);
    }

    private static MockHttpResponse CreateMonitorMetricsResponse(
        params (DateTimeOffset? TimeStamp, double? Average)[] datapoints)
    {
        var payload = new
        {
            cost = 0,
            namespace_ = "Microsoft.Storage/storageAccounts",
            value = new[]
            {
                new
                {
                    id = $"/subscriptions/{SubscriptionId}/resourceGroups/{ResourceGroup}/providers/Microsoft.Storage/storageAccounts/{StorageAccount}/providers/Microsoft.Insights/metrics/UsedCapacity",
                    type = "Microsoft.Insights/metrics",
                    name = new { value = "UsedCapacity", localizedValue = "Used capacity" },
                    unit = "Bytes",
                    timeseries = new[]
                    {
                        new
                        {
                            metadatavalues = (object[])[],
                            data = datapoints.Select(dp => new
                            {
                                timeStamp = dp.TimeStamp?.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
                                average = dp.Average
                            }).ToArray()
                        }
                    }
                }
            }
        };

        var json = JsonSerializer.Serialize(payload).Replace("\"namespace_\":", "\"namespace\":", StringComparison.Ordinal);
        var response = new MockHttpResponse(200, Encoding.UTF8.GetBytes(json));
        response.AddHeader("Content-Type", "application/json");
        return response;
    }

    [Test]
    public async Task PollUsedCapacityAsync_ShouldQueryUsedCapacityAndUseMetricValueTimeStampRatherThanPollTime()
    {
        // Arrange
        var pollNow = _timeProvider.GetUtcNow();
        var olderPointTime = pollNow.AddHours(-3);
        var latestDatapointTime = pollNow.AddMinutes(-45);
        const long expectedBytes = 2_500_000_000L;

        var service = CreateService(
            _ => CreateMonitorMetricsResponse((olderPointTime, 2_000_000_000d), (latestDatapointTime, (double)expectedBytes)),
            out var transport);

        // Act
        var readingResult = await service.PollUsedCapacityAsync(CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(readingResult.IsSuccess, Is.True);
            Assert.That(readingResult.Value.ObservedBytes, Is.EqualTo(expectedBytes));
            Assert.That(readingResult.Value.ObservedTimestamp, Is.EqualTo(latestDatapointTime),
                "LastObservedMetricTimestamp must equal real Azure Monitor datapoint TimeStamp, NEVER poll clock.");
            Assert.That(readingResult.Value.PolledAt, Is.EqualTo(pollNow));
            Assert.That(transport.CapturedRequests, Has.Count.EqualTo(1));

            var requestUri = Uri.UnescapeDataString(transport.CapturedRequests[0].Uri);
            Assert.That(requestUri, Does.Contain($"/subscriptions/{SubscriptionId}/resourceGroups/{ResourceGroup}/providers/Microsoft.Storage/storageAccounts/{StorageAccount}/providers/Microsoft.Insights/metrics").IgnoreCase);
            Assert.That(requestUri, Does.Contain("metricnames=UsedCapacity"));
            Assert.That(requestUri, Does.Contain("metricnamespace=Microsoft.Storage/storageAccounts"));
            Assert.That(requestUri, Does.Contain("aggregation=Average"));
        });
    }

    [Test]
    public async Task PollUsedCapacityAsync_WhenAzureMonitorReturnsNoDatapoints_ShouldReturnNullObservedTimestamp()
    {
        // Arrange
        var emptyJson = """{"value":[{"id":"m1","type":"Microsoft.Insights/metrics","name":{"value":"UsedCapacity","localizedValue":"Used capacity"},"unit":"Bytes","timeseries":[]}]}""";
        var service = CreateService(_ =>
        {
            var resp = new MockHttpResponse(200, Encoding.UTF8.GetBytes(emptyJson));
            resp.AddHeader("Content-Type", "application/json");
            return resp;
        }, out _);

        // Act
        var readingResult = await service.PollUsedCapacityAsync(CancellationToken.None);

        // Assert: Must NOT fabricate ObservedTimestamp = _timeProvider.GetUtcNow() when telemetry is missing
        if (readingResult.IsSuccess)
        {
            Assert.Multiple(() =>
            {
                Assert.That(readingResult.Value.ObservedTimestamp, Is.Null);
                Assert.That(readingResult.Value.ObservedBytes, Is.Null);
            });
        }
        else
        {
            Assert.That(readingResult.Error.Code, Is.EqualTo(StorageErrors.CapacityUnknownOrExceeded.Code));
        }
    }

    [Test]
    public async Task PollUsedCapacityAsync_WhenUsedCapacityHasOnlyNullAverages_ShouldFallbackToBlobCapacity()
    {
        // Arrange
        var pollNow = _timeProvider.GetUtcNow();
        var fallbackDatapointTime = pollNow.AddHours(-1);

        var service = CreateService(req =>
        {
            var decodedUri = Uri.UnescapeDataString(req.Uri);
            if (decodedUri.Contains("metricnames=BlobCapacity", StringComparison.Ordinal))
            {
                return CreateMonitorMetricsResponse((fallbackDatapointTime, 0d));
            }

            return CreateMonitorMetricsResponse((pollNow.AddHours(-2), null), (fallbackDatapointTime, null));
        }, out var transport);

        // Act
        var readingResult = await service.PollUsedCapacityAsync(CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(readingResult.IsSuccess, Is.True);
            Assert.That(readingResult.Value.ObservedBytes, Is.EqualTo(0L));
            Assert.That(readingResult.Value.ObservedTimestamp, Is.EqualTo(fallbackDatapointTime));
            Assert.That(readingResult.Value.PolledAt, Is.EqualTo(pollNow));
            Assert.That(transport.CapturedRequests, Has.Count.EqualTo(2));

            var fallbackUri = Uri.UnescapeDataString(transport.CapturedRequests[1].Uri);
            Assert.That(fallbackUri, Does.Contain("/blobServices/default/providers/Microsoft.Insights/metrics").IgnoreCase);
            Assert.That(fallbackUri, Does.Contain("metricnames=BlobCapacity"));
            Assert.That(fallbackUri, Does.Contain("metricnamespace=Microsoft.Storage/storageAccounts/blobServices"));
        });
    }

    [Test]
    public async Task PollUsedCapacityAsync_WhenAzureMonitorUnavailable503_ShouldFailClosedWithCapacityUnknownOrExceeded()
    {
        // Arrange
        var service = CreateService(
            _ => new MockHttpResponse(503, Encoding.UTF8.GetBytes("{\"error\":{\"code\":\"ServiceUnavailable\",\"message\":\"Azure Monitor unavailable.\"}}")),
            out _);

        // Act
        var result = await service.PollUsedCapacityAsync(CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo("Storage.CapacityUnknownOrExceeded"));
        });
    }

    [Test]
    public void ValidateCapacityGate_WhenObservedTimestampNullEvenIfPollIsFresh_ShouldFailClosedWithCapacityUnknownOrExceeded()
    {
        // Arrange (IT-EXV-038 Variant A: missing observation even though poll just occurred)
        var now = _timeProvider.GetUtcNow();
        var accounting = StorageVolumeAccounting.CreateSingleton(
            maxVolumeBytes: TenGiB,
            lastPhysicalBytesObserved: 1_000_000L,
            lastObservedMetricTimestamp: null,
            lastTelemetryPolledAt: now);

        var service = CreateService(_ => CreateMonitorMetricsResponse(), out _);

        // Act
        var gateResult = service.ValidateCapacityGate(accounting);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(gateResult.IsFailure, Is.True);
            Assert.That(gateResult.Error.Code, Is.EqualTo("Storage.CapacityUnknownOrExceeded"));
            Assert.That(gateResult.Error, Is.EqualTo(StorageErrors.CapacityUnknownOrExceeded));
        });
    }

    [Test]
    public async Task ValidateCapacityGate_WhenObservedTimestampStaleBeyond2HoursEvenIfPollSucceeded_ShouldFailClosed()
    {
        // Arrange (IT-EXV-038 Variant B: Poll succeeds at now, but Azure Monitor latest datapoint TimeStamp is 2h + 1s old)
        var now = _timeProvider.GetUtcNow();
        var staleDatapointTime = now.AddHours(-2).AddSeconds(-1);
        var service = CreateService(
            _ => CreateMonitorMetricsResponse((staleDatapointTime, 500_000_000d)),
            out _);

        var reading = await service.PollUsedCapacityAsync(CancellationToken.None);
        Assert.That(reading.IsSuccess, Is.True);

        var accounting = StorageVolumeAccounting.CreateSingleton(maxVolumeBytes: TenGiB);
        accounting.RecordTelemetryObservation(reading.Value.ObservedBytes, reading.Value.ObservedTimestamp, reading.Value.PolledAt);

        // Act
        var gateResult = service.ValidateCapacityGate(accounting);

        // Assert: LastTelemetryPolledAt == now cannot mask stale LastObservedMetricTimestamp
        Assert.Multiple(() =>
        {
            Assert.That(accounting.LastTelemetryPolledAt, Is.EqualTo(now));
            Assert.That(accounting.LastObservedMetricTimestamp, Is.EqualTo(staleDatapointTime));
            Assert.That(gateResult.IsFailure, Is.True);
            Assert.That(gateResult.Error.Code, Is.EqualTo("Storage.CapacityUnknownOrExceeded"));
        });
    }

    [Test]
    public void ValidateCapacityGate_WhenPhysicalBytesEqualsOrExceedsThreshold_ShouldFailClosedWithCapacityUnknownOrExceeded()
    {
        // Arrange (IT-EXV-038 Variant C: Fresh timestamp, but LastPhysicalBytesObserved >= MaxPhysicalThreshold)
        var now = _timeProvider.GetUtcNow();
        var atThreshold = StorageVolumeAccounting.CreateSingleton(
            maxVolumeBytes: TenGiB,
            lastPhysicalBytesObserved: NineGiB,
            lastObservedMetricTimestamp: now.AddMinutes(-5),
            lastTelemetryPolledAt: now);

        var aboveThreshold = StorageVolumeAccounting.CreateSingleton(
            maxVolumeBytes: TenGiB,
            lastPhysicalBytesObserved: NineGiB + 1,
            lastObservedMetricTimestamp: now.AddMinutes(-5),
            lastTelemetryPolledAt: now);

        var service = CreateService(_ => CreateMonitorMetricsResponse(), out _, maxPhysicalThresholdBytes: NineGiB);

        // Act
        var atResult = service.ValidateCapacityGate(atThreshold);
        var aboveResult = service.ValidateCapacityGate(aboveThreshold);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(atResult.IsFailure, Is.True);
            Assert.That(atResult.Error.Code, Is.EqualTo("Storage.CapacityUnknownOrExceeded"));
            Assert.That(aboveResult.IsFailure, Is.True);
            Assert.That(aboveResult.Error.Code, Is.EqualTo("Storage.CapacityUnknownOrExceeded"));
        });
    }

    [Test]
    public void ValidateCapacityGate_WhenFreshWithin2HoursAndBelowThreshold_ShouldSucceed()
    {
        // Arrange (Boundary: exactly 2h00m00s ago and 1 byte below threshold)
        var now = _timeProvider.GetUtcNow();
        var accounting = StorageVolumeAccounting.CreateSingleton(
            maxVolumeBytes: TenGiB,
            lastPhysicalBytesObserved: NineGiB - 1,
            lastObservedMetricTimestamp: now.AddHours(-2),
            lastTelemetryPolledAt: now);

        var service = CreateService(_ => CreateMonitorMetricsResponse(), out _, maxPhysicalThresholdBytes: NineGiB);

        // Act
        var result = service.ValidateCapacityGate(accounting);

        // Assert
        Assert.That(result.IsSuccess, Is.True);
    }

    private sealed class StaticTokenCredential(TimeProvider timeProvider) : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            new("test-arm-token", timeProvider.GetUtcNow().AddHours(1));

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new AccessToken("test-arm-token", timeProvider.GetUtcNow().AddHours(1)));
    }

    private sealed record CapturedMonitorRequest(RequestMethod Method, string Uri);

    private sealed class MockArmTransport(Func<CapturedMonitorRequest, MockHttpResponse> handler) : HttpPipelineTransport
    {
        public List<CapturedMonitorRequest> CapturedRequests { get; } = [];

        public override Request CreateRequest() => new MockHttpRequest();

        public override void Process(HttpMessage message)
        {
            var captured = new CapturedMonitorRequest(message.Request.Method, message.Request.Uri.ToString());
            CapturedRequests.Add(captured);
            message.Response = handler(captured);
        }

        public override ValueTask ProcessAsync(HttpMessage message)
        {
            Process(message);
            return ValueTask.CompletedTask;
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

        protected override void SetHeader(string name, string value) => _headers[name] = [value];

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

        public override void Dispose() => ContentStream?.Dispose();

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
