using System.Reflection;
using System.Text.Json;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Api.IntegrationTests.Serialization;

[TestFixture]
public sealed class ZoneMapPayloadBudgetGuardTests
{
    private ServiceProvider _serviceProvider = null!;
    private IZoneMapPayloadBudgetGuard _guard = null!;
    private IActionResultExecutor<ObjectResult> _executor = null!;
    private JsonSerializerOptions _mvcEffectiveOptions = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Cors:AllowedOrigins:0"] = "http://localhost:4200"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPresentation(configuration);

        _serviceProvider = services.BuildServiceProvider();
        _guard = _serviceProvider.GetRequiredService<IZoneMapPayloadBudgetGuard>();
        _executor = _serviceProvider.GetRequiredService<IActionResultExecutor<ObjectResult>>();

        var jsonOptions = _serviceProvider.GetRequiredService<IOptions<JsonOptions>>();
        _mvcEffectiveOptions = new JsonSerializerOptions(jsonOptions.Value.JsonSerializerOptions)
        {
            Encoder = jsonOptions.Value.JsonSerializerOptions.Encoder
                ?? System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _serviceProvider.Dispose();
    }

    [TestCase(ZoneMapReadPolicy.MaxUtf8ResponseBytes - 1, true)]
    [TestCase(ZoneMapReadPolicy.MaxUtf8ResponseBytes, true)]
    [TestCase(ZoneMapReadPolicy.MaxUtf8ResponseBytes + 1, false)]
    public async Task EnsureWithinBudget_AtExactByteBoundaries_ShouldMatchMvcObjectResultExecutorOutput(
        int targetUtf8Bytes,
        bool expectedSuccess)
    {
        var dto = await CreatePayloadWithExactMvcSerializedBytesAsync(
            targetUtf8Bytes,
            includeEscapedAndUnicodeContent: false);

        var mvcBytes = await ExecuteObjectResultToBytesAsync(dto);
        var result = _guard.EnsureWithinBudget(dto, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(mvcBytes, Has.Length.EqualTo(targetUtf8Bytes),
                $"Synthetic ZoneMapListResponse must serialize to exactly {targetUtf8Bytes} UTF-8 bytes through MVC ObjectResultExecutor.");
            Assert.That(result.IsSuccess, Is.EqualTo(expectedSuccess));
            if (!expectedSuccess)
            {
                Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.MapReadLimitExceeded.Code));
            }
        });
    }

    [TestCase(ZoneMapReadPolicy.MaxUtf8ResponseBytes, true)]
    [TestCase(ZoneMapReadPolicy.MaxUtf8ResponseBytes + 1, false)]
    public async Task EnsureWithinBudget_WithQuotesBackslashesControlCharsUnicodeAndDoubles_ShouldMatchMvcOutputExactly(
        int targetUtf8Bytes,
        bool expectedSuccess)
    {
        var dto = await CreatePayloadWithExactMvcSerializedBytesAsync(
            targetUtf8Bytes,
            includeEscapedAndUnicodeContent: true);

        var mvcBytes = await ExecuteObjectResultToBytesAsync(dto);
        var result = _guard.EnsureWithinBudget(dto, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(mvcBytes, Has.Length.EqualTo(targetUtf8Bytes));
            Assert.That(result.IsSuccess, Is.EqualTo(expectedSuccess));
            if (!expectedSuccess)
            {
                Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.MapReadLimitExceeded.Code));
            }
        });
    }

    [Test]
    public async Task BoundedByteCountingStream_ShouldWriteInMultipleBoundedChunksAndShortCircuitImmediatelyAboveLimit()
    {
        var streamType = _guard.GetType().GetNestedType("BoundedByteCountingStream", BindingFlags.NonPublic);
        Assert.That(streamType, Is.Not.Null, "BoundedByteCountingStream nested type must exist.");

        var exactLimitDto = await CreatePayloadWithExactMvcSerializedBytesAsync(
            ZoneMapReadPolicy.MaxUtf8ResponseBytes,
            includeEscapedAndUnicodeContent: true);

        using (var exactStream = (Stream)Activator.CreateInstance(
            streamType!,
            (long)ZoneMapReadPolicy.MaxUtf8ResponseBytes,
            CancellationToken.None)!)
        {
            JsonSerializer.Serialize(exactStream, exactLimitDto, _mvcEffectiveOptions);
            var writeCallCount = (int)streamType!.GetProperty("WriteCallCount")!.GetValue(exactStream)!;

            Assert.Multiple(() =>
            {
                Assert.That(exactStream.Length, Is.EqualTo(ZoneMapReadPolicy.MaxUtf8ResponseBytes));
                Assert.That(exactStream.Position, Is.EqualTo(ZoneMapReadPolicy.MaxUtf8ResponseBytes));
                Assert.That(writeCallCount, Is.GreaterThan(10),
                    "JsonSerializer.Serialize(Stream, ...) must write in multiple bounded chunks rather than a single full-payload buffer.");
            });
        }

        var oversizedDto = await CreatePayloadWithExactMvcSerializedBytesAsync(
            2_400_000,
            includeEscapedAndUnicodeContent: false);

        using (var shortCircuitStream = (Stream)Activator.CreateInstance(
            streamType!,
            (long)ZoneMapReadPolicy.MaxUtf8ResponseBytes,
            CancellationToken.None)!)
        {
            var ex = Assert.Catch(() =>
                JsonSerializer.Serialize(shortCircuitStream, oversizedDto, _mvcEffectiveOptions));
            var writeCallCount = (int)streamType!.GetProperty("WriteCallCount")!.GetValue(shortCircuitStream)!;

            Assert.Multiple(() =>
            {
                Assert.That(ex, Is.Not.Null);
                Assert.That(ex!.GetType().Name, Is.EqualTo("PayloadBudgetExceededException"));
                Assert.That(writeCallCount, Is.GreaterThan(10));
                Assert.That(shortCircuitStream.Length, Is.GreaterThan(ZoneMapReadPolicy.MaxUtf8ResponseBytes));
                Assert.That(shortCircuitStream.Length, Is.LessThan(1_700_000),
                    "Stream must abort immediately on the first chunk that crosses MaxUtf8ResponseBytes without serializing the full 2.4 MB payload.");
            });
        }
    }

    [Test]
    public async Task BoundedByteCountingStream_WhenNearLongMaxValue_ShouldThrowOverflowExceptionAndSupportStreamContract()
    {
        var streamType = _guard.GetType().GetNestedType("BoundedByteCountingStream", BindingFlags.NonPublic);
        Assert.That(streamType, Is.Not.Null);

        using var stream = (Stream)Activator.CreateInstance(
            streamType!,
            long.MaxValue,
            CancellationToken.None)!;

        Assert.Multiple(() =>
        {
            Assert.That(stream.CanRead, Is.False);
            Assert.That(stream.CanSeek, Is.False);
            Assert.That(stream.CanWrite, Is.True);
            Assert.Throws<NotSupportedException>(() => stream.Position = 0);
            Assert.Throws<NotSupportedException>(() => _ = stream.Read(new byte[4], 0, 4));
            Assert.Throws<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
            Assert.Throws<NotSupportedException>(() => stream.SetLength(0));
            Assert.Throws<ArgumentNullException>(() => stream.Write(null!, 0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => stream.Write(new byte[4], -1, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => stream.Write(new byte[4], 0, -1));
            Assert.Throws<ArgumentException>(() => stream.Write(new byte[4], 2, 3));
        });

        await stream.FlushAsync(CancellationToken.None);
        stream.WriteByte(0x41);
        await stream.WriteAsync(new byte[] { 1, 2, 3 }.AsMemory(0, 3), CancellationToken.None);
        Assert.That(stream.Length, Is.EqualTo(4));

        var totalBytesField = streamType!.GetField("_totalBytes", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(totalBytesField, Is.Not.Null);
        totalBytesField!.SetValue(stream, long.MaxValue - 2);

        Assert.Throws<OverflowException>(() => stream.Write([1, 2, 3, 4]));
    }

    [Test]
    public void EnsureWithinBudget_WhenNullOrCancelled_ShouldThrowExpectedException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var streamType = _guard.GetType().GetNestedType("BoundedByteCountingStream", BindingFlags.NonPublic)!;
        using var syncStream = (Stream)Activator.CreateInstance(streamType, 100L, CancellationToken.None)!;
        syncStream.Flush();
        byte[] sampleBytes = [1, 2, 3];
        syncStream.Write(sampleBytes, 0, sampleBytes.Length);

        Assert.Multiple(() =>
        {
            Assert.That(syncStream.Length, Is.EqualTo(3));
            Assert.Throws<ArgumentNullException>(() => _guard.EnsureWithinBudget(null!));
            Assert.Throws<OperationCanceledException>(() =>
                _guard.EnsureWithinBudget(new ZoneMapListResponse([]), cts.Token));
        });
    }

    private async Task<ZoneMapListResponse> CreatePayloadWithExactMvcSerializedBytesAsync(
        int targetBytes,
        bool includeEscapedAndUnicodeContent)
    {
        var orchardId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var baseRing = CreateSyntheticRing(220);
        var items = new List<ZoneResponse>();

        var prefixName = includeEscapedAndUnicodeContent
            ? "Khu \"Bưởi Da Xanh\" \\ ĐBSCL \t\n\u0001 — Phân khu mẫu"
            : "Zone-Standard-Payload-Item";

        var zoneIdSeed = 1;
        while (true)
        {
            var probeItems = new List<ZoneResponse>(items)
            {
                CreateSyntheticZone(orchardId, zoneIdSeed, string.Empty, baseRing)
            };
            var probeDto = new ZoneMapListResponse(probeItems);
            var probeBytes = (await ExecuteObjectResultToBytesAsync(probeDto)).Length;

            if (targetBytes - probeBytes <= 30_000)
            {
                var padLength = targetBytes - probeBytes;
                Assert.That(padLength, Is.GreaterThanOrEqualTo(0),
                    "Probe payload must not exceed target byte count before padding.");

                items.Add(CreateSyntheticZone(orchardId, zoneIdSeed, new string('A', padLength), baseRing));
                return new ZoneMapListResponse(items);
            }

            items.Add(CreateSyntheticZone(orchardId, zoneIdSeed, prefixName, baseRing));
            zoneIdSeed++;
        }
    }

    private static ZoneResponse CreateSyntheticZone(
        Guid orchardId,
        int index,
        string zoneName,
        double[][][] coordinates)
    {
        var zoneId = Guid.Parse($"00000000-0000-0000-0000-{index:D12}");
        var code = $"ZN-{index:D6}";
        return new ZoneResponse(
            zoneId,
            orchardId,
            zoneName,
            new GeoJsonPolygon("Polygon", coordinates),
            "AAAAAAAAB9E=");
    }

    private static double[][][] CreateSyntheticRing(int vertexCount)
    {
        var ring = new double[vertexCount][];
        for (var i = 0; i < vertexCount - 1; i++)
        {
            var lon = 105.70000001 + (i * 0.00012345);
            var lat = 10.00000001 + ((i % 17) * 0.00023456);
            ring[i] = [lon, lat];
        }

        ring[vertexCount - 1] = ring[0];
        return [ring];
    }

    private async Task<byte[]> ExecuteObjectResultToBytesAsync(ZoneMapListResponse dto)
    {
        var httpContext = new DefaultHttpContext
        {
            RequestServices = _serviceProvider
        };
        using var responseStream = new MemoryStream();
        httpContext.Response.Body = responseStream;

        var actionContext = new ActionContext(
            httpContext,
            new RouteData(),
            new ActionDescriptor());

        var objectResult = new OkObjectResult(dto);
        await _executor.ExecuteAsync(actionContext, objectResult);
        await httpContext.Response.Body.FlushAsync();
        return responseStream.ToArray();
    }
}
