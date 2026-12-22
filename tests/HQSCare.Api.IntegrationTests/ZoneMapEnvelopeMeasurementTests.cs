using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests;

[TestFixture]
public sealed class ZoneMapEnvelopeMeasurementTests
{
    private static readonly GeometryFactory Wgs84Factory = new(new PrecisionModel(), Zone.SridWgs84);

    private CustomWebApplicationFactory _factory = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        var connString = CustomWebApplicationFactory.GetIntegrationConnectionString();
        CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connString);
        _factory = new CustomWebApplicationFactory();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    private sealed record ZoneMapListMeasurementDto(IReadOnlyList<ZoneResponse> Items);

    private sealed record EnvelopeSpec(
        string Id,
        int ZoneCount,
        int ExteriorRingPoints,
        int InteriorHoleCount,
        int PointsPerInteriorHole)
    {
        public int ExpectedPointsPerZone => ExteriorRingPoints + (InteriorHoleCount * PointsPerInteriorHole);
        public long ExpectedTotalPoints => (long)ZoneCount * ExpectedPointsPerZone;
    }

    private enum PayloadMode
    {
        Normal,
        MeasuredStress
    }

    private sealed class PayloadLimitExceededException(long limitBytes, long attemptedBytes)
        : InvalidOperationException(
            string.Create(
                CultureInfo.InvariantCulture,
                $"Serialized UTF-8 payload ({attemptedBytes} bytes) exceeded the configured limit ({limitBytes} bytes)."))
    {
        public long LimitBytes { get; } = limitBytes;
        public long AttemptedBytes { get; } = attemptedBytes;
    }

    private sealed class BoundedByteCountingStream : Stream
    {
        private readonly long _maxBytes;
        private readonly CancellationToken _cancellationToken;
        private long _totalBytesWritten;

        public BoundedByteCountingStream(long maxBytes, CancellationToken cancellationToken = default)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
            _maxBytes = maxBytes;
            _cancellationToken = cancellationToken;
        }

        public long TotalBytesWritten => _totalBytesWritten;

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => _totalBytesWritten;

        public override long Position
        {
            get => _totalBytesWritten;
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            ArgumentNullException.ThrowIfNull(buffer);
            ArgumentOutOfRangeException.ThrowIfNegative(offset);
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            if (offset + count > buffer.Length)
            {
                throw new ArgumentException("The sum of offset and count is larger than the buffer length.");
            }

            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            AccountBytes(buffer.Length);
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(_cancellationToken, cancellationToken);
            linkedCts.Token.ThrowIfCancellationRequested();
            AccountBytes(buffer.Length);
            return ValueTask.CompletedTask;
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            Write(buffer, offset, count);
            return Task.CompletedTask;
        }

        private void AccountBytes(int count)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            var nextTotal = checked(_totalBytesWritten + count);
            if (nextTotal > _maxBytes)
            {
                throw new PayloadLimitExceededException(_maxBytes, nextTotal);
            }

            _totalBytesWritten = nextTotal;
        }
    }

    private static readonly EnvelopeSpec[] SyntheticEnvelopes =
    [
        new("E1", ZoneCount: 25, ExteriorRingPoints: 16, InteriorHoleCount: 1, PointsPerInteriorHole: 8),
        new("E2", ZoneCount: 100, ExteriorRingPoints: 30, InteriorHoleCount: 2, PointsPerInteriorHole: 10),
        new("E3", ZoneCount: 250, ExteriorRingPoints: 50, InteriorHoleCount: 2, PointsPerInteriorHole: 15),
        new("E4", ZoneCount: 500, ExteriorRingPoints: 60, InteriorHoleCount: 2, PointsPerInteriorHole: 20)
    ];

    [Test]
    public void MvcJsonOptions_AndSql64BitAggregateTranslation_ShouldMatchPhaseMRequirements()
    {
        using var scope = _factory.Services.CreateScope();
        var mvcJsonOptions = scope.ServiceProvider
            .GetRequiredService<IOptions<JsonOptions>>()
            .Value
            .JsonSerializerOptions;

        var executor = scope.ServiceProvider.GetService<IActionResultExecutor<ObjectResult>>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var sampleOrchardId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var aggregateQuery = db.Zones
            .AsNoTracking()
            .Where(z => z.MemberOrchardId == sampleOrchardId)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                ZoneCount = g.LongCount(),
                TotalPoints = g.Sum(z => (long)z.ZonePolygon.NumPoints)
            });

        var sql = aggregateQuery.ToQueryString();
        TestContext.Progress.WriteLine($"[PHASE_M_SQL_TRANSLATION] {sql.ReplaceLineEndings(" ")}");

        Assert.Multiple(() =>
        {
            Assert.That(mvcJsonOptions.PropertyNamingPolicy, Is.EqualTo(JsonNamingPolicy.CamelCase));
            Assert.That(mvcJsonOptions.NumberHandling, Is.EqualTo(JsonNumberHandling.Strict));
            Assert.That(mvcJsonOptions.Converters.Any(c => c is JsonStringEnumConverter), Is.True);
            Assert.That(executor, Is.Not.Null);
            Assert.That(sql, Does.Contain("COUNT_BIG"));
            Assert.That(sql, Does.Contain("STNumPoints()"));
            Assert.That(sql, Does.Contain("bigint"));
        });
    }

    [Test]
    public async Task SyntheticEnvelopes_E1ToE4_NormalAndMeasuredStress_ShouldMeasureSql64BitAggregatesAndMvcByteCounts()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var ct = cts.Token;

        var mvcOptionsOriginal = _factory.Services
            .GetRequiredService<IOptions<JsonOptions>>()
            .Value
            .JsonSerializerOptions;
        var clonedMvcOptions = new JsonSerializerOptions(mvcOptionsOriginal);
        var relaxedMvcOptions = new JsonSerializerOptions(mvcOptionsOriginal)
        {
            Encoder = mvcOptionsOriginal.Encoder ?? JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        foreach (var mode in new[] { PayloadMode.Normal, PayloadMode.MeasuredStress })
        {
            foreach (var spec in SyntheticEnvelopes)
            {
                ct.ThrowIfCancellationRequested();

                var (orchardId, ownerId) = await SeedOrchardEnvelopeAsync(spec, mode, ct);

                long sqlZoneCount;
                long sqlTotalPoints;
                long standaloneLongCount;
                long standaloneSumPoints;
                double sqlAggregateMs;
                double sqlRawCopyMs;
                bool transactionClearedBeforeMapping;

                List<(Guid Id, Guid MemberOrchardId, string ZoneName, Polygon ZonePolygon, byte[] RowVersion)> rawRows;

                using (var readScope = _factory.Services.CreateScope())
                {
                    var db = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

                    var swSqlAgg = Stopwatch.StartNew();
                    await using (var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct))
                    {
                        var orchardExists = await db.MemberOrchards
                            .AsNoTracking()
                            .AnyAsync(o => o.Id == orchardId && o.OwnerId == ownerId, ct);
                        Assert.That(orchardExists, Is.True, "Orchard ownership check must succeed inside Serializable transaction.");

                        standaloneLongCount = await db.Zones
                            .AsNoTracking()
                            .Where(z => z.MemberOrchardId == orchardId)
                            .LongCountAsync(ct);

                        standaloneSumPoints = await db.Zones
                            .AsNoTracking()
                            .Where(z => z.MemberOrchardId == orchardId)
                            .SumAsync(z => (long)z.ZonePolygon.NumPoints, ct);

                        var groupedStats = await db.Zones
                            .AsNoTracking()
                            .Where(z => z.MemberOrchardId == orchardId)
                            .GroupBy(_ => 1)
                            .Select(g => new
                            {
                                ZoneCount = g.LongCount(),
                                TotalPoints = g.Sum(z => (long)z.ZonePolygon.NumPoints)
                            })
                            .FirstOrDefaultAsync(ct);

                        Assert.That(groupedStats, Is.Not.Null);
                        sqlZoneCount = groupedStats!.ZoneCount;
                        sqlTotalPoints = groupedStats.TotalPoints;
                        swSqlAgg.Stop();
                        sqlAggregateMs = swSqlAgg.Elapsed.TotalMilliseconds;

                        var swRaw = Stopwatch.StartNew();
                        var rows = await db.Zones
                            .AsNoTracking()
                            .Where(z => z.MemberOrchardId == orchardId)
#if NAME_KEY_DROP
                            .OrderBy(z => z.ZoneName)
#else
                            .OrderBy(z => EF.Property<string>(z, "ZoneCode"))
#endif
                            .ThenBy(z => z.Id)
                            .Select(z => new
                            {
                                z.Id,
                                z.MemberOrchardId,
#if !NAME_KEY_DROP
                                ZoneCode = EF.Property<string>(z, "ZoneCode"),
#endif
                                z.ZoneName,
                                z.ZonePolygon,
                                z.RowVersion
                            })
                            .ToListAsync(ct);

                        rawRows = rows
                            .Select(r => (r.Id, r.MemberOrchardId, r.ZoneName, r.ZonePolygon, r.RowVersion))
                            .ToList();

                        await transaction.CommitAsync(ct);
                        swRaw.Stop();
                        sqlRawCopyMs = swRaw.Elapsed.TotalMilliseconds;
                    }

                    transactionClearedBeforeMapping = db.Database.CurrentTransaction is null;
                }

                var allocBefore = GC.GetAllocatedBytesForCurrentThread();
                var swMap = Stopwatch.StartNew();
                var items = new List<ZoneResponse>(rawRows.Count);
                long hydratedCoordinatePairs = 0;
                var hydratedInteriorRings = 0;

                foreach (var row in rawRows)
                {
                    ct.ThrowIfCancellationRequested();
                    var geoDto = GeoJsonPolygonParser.FromPolygon(row.ZonePolygon);
                    Assert.That(geoDto, Is.Not.Null);

                    hydratedInteriorRings += geoDto!.Coordinates.Length - 1;
                    foreach (var ring in geoDto.Coordinates)
                    {
                        hydratedCoordinatePairs += ring.Length;
                    }

                    items.Add(new ZoneResponse(
                        row.Id,
                        row.MemberOrchardId,
                        row.ZoneName,
                        geoDto,
                        RowVersionHelper.ToBase64(row.RowVersion)));
                }

                var envelopeDto = new ZoneMapListMeasurementDto(items);
                swMap.Stop();
                var mappingMs = swMap.Elapsed.TotalMilliseconds;

                var swSerializer = Stopwatch.StartNew();
                using var serializerCountingStream = new BoundedByteCountingStream(long.MaxValue, ct);
                JsonSerializer.Serialize(serializerCountingStream, envelopeDto, clonedMvcOptions);
                swSerializer.Stop();
                var serializerMs = swSerializer.Elapsed.TotalMilliseconds;
                var serializerDefaultEncoderBytes = serializerCountingStream.TotalBytesWritten;

                using var relaxedCountingStream = new BoundedByteCountingStream(long.MaxValue, ct);
                JsonSerializer.Serialize(relaxedCountingStream, envelopeDto, relaxedMvcOptions);
                var serializerRelaxedEncoderBytes = relaxedCountingStream.TotalBytesWritten;

                long mvcExecutorBytes;
                double mvcExecutorMs;
                using (var execScope = _factory.Services.CreateScope())
                {
                    var executor = execScope.ServiceProvider.GetRequiredService<IActionResultExecutor<ObjectResult>>();
                    var httpContext = new DefaultHttpContext
                    {
                        RequestServices = execScope.ServiceProvider
                    };
                    using var formatterCountingStream = new BoundedByteCountingStream(long.MaxValue, ct);
                    httpContext.Response.Body = formatterCountingStream;

                    var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
                    var objectResult = new ObjectResult(envelopeDto)
                    {
                        StatusCode = StatusCodes.Status200OK,
                        DeclaredType = typeof(ZoneMapListMeasurementDto)
                    };

                    var swExec = Stopwatch.StartNew();
                    await executor.ExecuteAsync(actionContext, objectResult);
                    await httpContext.Response.Body.FlushAsync(ct);
                    swExec.Stop();

                    mvcExecutorMs = swExec.Elapsed.TotalMilliseconds;
                    mvcExecutorBytes = formatterCountingStream.TotalBytesWritten;
                }

                var allocAfter = GC.GetAllocatedBytesForCurrentThread();
                var allocatedBytes = allocAfter - allocBefore;

                using var rejectionStream = new BoundedByteCountingStream(serializerDefaultEncoderBytes - 1, ct);
                var ex = Assert.Throws<PayloadLimitExceededException>(
                    () => JsonSerializer.Serialize(rejectionStream, envelopeDto, clonedMvcOptions));

                Assert.Multiple(() =>
                {
                    Assert.That(transactionClearedBeforeMapping, Is.True, "Serializable transaction must be committed and disposed before mapping and byte counting.");
                    Assert.That(standaloneLongCount, Is.EqualTo(spec.ZoneCount));
                    Assert.That(standaloneSumPoints, Is.EqualTo(spec.ExpectedTotalPoints));
                    Assert.That(sqlZoneCount, Is.EqualTo(spec.ZoneCount));
                    Assert.That(sqlTotalPoints, Is.EqualTo(spec.ExpectedTotalPoints));
                    Assert.That(hydratedCoordinatePairs, Is.EqualTo(sqlTotalPoints));
                    Assert.That(hydratedInteriorRings, Is.EqualTo(spec.ZoneCount * spec.InteriorHoleCount));
                    Assert.That(mvcExecutorBytes, Is.EqualTo(serializerRelaxedEncoderBytes), "MVC ObjectResult executor uses UnsafeRelaxedJsonEscaping when JsonOptions.Encoder is null.");
                    Assert.That(serializerDefaultEncoderBytes, Is.GreaterThanOrEqualTo(mvcExecutorBytes), "Default JavaScriptEncoder must be >= MVC UnsafeRelaxedJsonEscaping byte count.");
                    Assert.That(ex!.LimitBytes, Is.EqualTo(serializerDefaultEncoderBytes - 1));
                    Assert.That(ex.AttemptedBytes, Is.GreaterThan(serializerDefaultEncoderBytes - 1));
                });

                await TestContext.Progress.WriteLineAsync(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"[PHASE_M_ENVELOPE] env={spec.Id} mode={mode} zones={sqlZoneCount} sqlPointsBigInt={sqlTotalPoints} hydratedPoints={hydratedCoordinatePairs} holes={hydratedInteriorRings} serializerDefaultUtf8Bytes={serializerDefaultEncoderBytes} mvcExecutorUtf8Bytes={mvcExecutorBytes} sqlAggMs={sqlAggregateMs:F2} sqlRawCopyMs={sqlRawCopyMs:F2} mapMs={mappingMs:F2} serCountMs={serializerMs:F2} mvcExecMs={mvcExecutorMs:F2} threadAllocBytes={allocatedBytes}"));
            }
        }
    }

    [Test]
    public async Task MeasuredStressDoubles_AndEscapedStrings_SerializerOnlyAndMvcFormatter_ShouldReportActualLengths()
    {
        using var scope = _factory.Services.CreateScope();
        var mvcOptions = new JsonSerializerOptions(
            scope.ServiceProvider.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions);
        var executor = scope.ServiceProvider.GetRequiredService<IActionResultExecutor<ObjectResult>>();

        (string Label, double Value)[] candidateDoubles =
        [
            ("Typical7Decimals_PosLon", 106.1234567),
            ("Typical7Decimals_PosLat", 10.1234567),
            ("NegLon_17SigDigits_A", -109.99999999999999),
            ("NegLon_17SigDigits_B", -179.99999999999997),
            ("NegLat_17SigDigits_A", -23.999999999999996),
            ("NegLat_17SigDigits_B", -89.999999999999986),
            ("NegScientific_NearZero_E10", -1.2345678901234567E-10),
            ("NegScientific_NearZero_E100", -1.2345678901234567E-100),
            ("NegScientific_MinNormal", -2.2250738585072014E-308),
            ("NegSubnormal_MaxLength", BitConverter.Int64BitsToDouble(unchecked((long)0x800FFFFFFFFFFFFFUL))),
            ("NegSubnormal_Epsilon", -double.Epsilon)
        ];

        var maxSingleDoubleBytes = 0;
        var maxSingleDoubleLabel = string.Empty;

        foreach (var (label, value) in candidateDoubles)
        {
            Assert.That(double.IsFinite(value), Is.True);
            Assert.That(value, Is.InRange(-180.0, 180.0));

            using var s = new BoundedByteCountingStream(1024);
            JsonSerializer.Serialize(s, value, mvcOptions);
            var len = (int)s.TotalBytesWritten;
            var jsonText = JsonSerializer.Serialize(value, mvcOptions);

            if (len > maxSingleDoubleBytes)
            {
                maxSingleDoubleBytes = len;
                maxSingleDoubleLabel = label;
            }

            await TestContext.Progress.WriteLineAsync(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"[PHASE_M_DOUBLE_SCAN] label={label} utf8Bytes={len} json={jsonText}"));
        }

        var normalCode35 = $"ZN-{Guid.Parse("4f8a9c1e-7b2d-4e6f-8a9b-0c1d2e3f4a5b"):N}".ToUpperInvariant();
        var legacyCode50 = BuildStressZoneCode50(1);
        var normalName30 = BuildNormalZoneName30(1);
        var escapedName100 = BuildEscapedStressZoneName100();

        var relaxedMvcOptions = new JsonSerializerOptions(mvcOptions)
        {
            Encoder = mvcOptions.Encoder ?? JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        var normalNameJsonBytes = JsonSerializer.SerializeToUtf8Bytes(normalName30, mvcOptions).Length;
        var normalNameRelaxedJsonBytes = JsonSerializer.SerializeToUtf8Bytes(normalName30, relaxedMvcOptions).Length;
        var escapedNameJsonBytes = JsonSerializer.SerializeToUtf8Bytes(escapedName100, mvcOptions).Length;
        var escapedNameRelaxedJsonBytes = JsonSerializer.SerializeToUtf8Bytes(escapedName100, relaxedMvcOptions).Length;

        await TestContext.Progress.WriteLineAsync(
            string.Create(
                CultureInfo.InvariantCulture,
                $"[PHASE_M_STRING_SCAN] normalCodeChars={normalCode35.Length} legacyCodeChars={legacyCode50.Length} normalNameChars={normalName30.Length} normalNameDefaultJsonBytes={normalNameJsonBytes} normalNameMvcRelaxedJsonBytes={normalNameRelaxedJsonBytes} escapedNameChars={escapedName100.Length} escapedNameDefaultJsonBytes={escapedNameJsonBytes} escapedNameMvcRelaxedJsonBytes={escapedNameRelaxedJsonBytes} maxDoubleLabel={maxSingleDoubleLabel} maxDoubleBytes={maxSingleDoubleBytes}"));

        // Serializer-only extreme finite double stress case (separated from SQL-persisted geometry claims)
        var extremeLon = -1.2345678901234567E-100;
        var extremeLat = -2.2250738585072014E-308;

        foreach (var spec in SyntheticEnvelopes)
        {
            var syntheticItems = new List<ZoneResponse>(spec.ZoneCount);
            var rowVersionBase64 = Convert.ToBase64String(new byte[] { 0, 0, 0, 0, 0, 0, 0x1F, 0x40 });
            var orchardId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

            for (var i = 0; i < spec.ZoneCount; i++)
            {
                var rings = new double[1 + spec.InteriorHoleCount][][];
                rings[0] = BuildConstantCoordinateRing(spec.ExteriorRingPoints, extremeLon, extremeLat);
                for (var h = 0; h < spec.InteriorHoleCount; h++)
                {
                    rings[h + 1] = BuildConstantCoordinateRing(spec.PointsPerInteriorHole, extremeLon, extremeLat);
                }

                syntheticItems.Add(new ZoneResponse(
                    CreateDeterministicGuid(9000, i + 1),
                    orchardId,
                    escapedName100,
                    new GeoJsonPolygon("Polygon", rings),
                    rowVersionBase64));
            }

            var serializerOnlyEnvelope = new ZoneMapListMeasurementDto(syntheticItems);

            using var serStream = new BoundedByteCountingStream(long.MaxValue);
            JsonSerializer.Serialize(serStream, serializerOnlyEnvelope, mvcOptions);

            using var relaxedSerStream = new BoundedByteCountingStream(long.MaxValue);
            JsonSerializer.Serialize(relaxedSerStream, serializerOnlyEnvelope, relaxedMvcOptions);

            var httpContext = new DefaultHttpContext
            {
                RequestServices = scope.ServiceProvider
            };
            using var fmtStream = new BoundedByteCountingStream(long.MaxValue);
            httpContext.Response.Body = fmtStream;
            await executor.ExecuteAsync(
                new ActionContext(httpContext, new RouteData(), new ActionDescriptor()),
                new ObjectResult(serializerOnlyEnvelope) { StatusCode = StatusCodes.Status200OK });
            await httpContext.Response.Body.FlushAsync();

            Assert.Multiple(() =>
            {
                Assert.That(fmtStream.TotalBytesWritten, Is.EqualTo(relaxedSerStream.TotalBytesWritten));
                Assert.That(serStream.TotalBytesWritten, Is.GreaterThanOrEqualTo(fmtStream.TotalBytesWritten));
            });

            await TestContext.Progress.WriteLineAsync(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"[PHASE_M_SERIALIZER_ONLY_STRESS] env={spec.Id} zones={spec.ZoneCount} totalPoints={spec.ExpectedTotalPoints} serializerDefaultUtf8Bytes={serStream.TotalBytesWritten} mvcExecutorUtf8Bytes={fmtStream.TotalBytesWritten}"));
        }

        Assert.Multiple(() =>
        {
            Assert.That(normalCode35.Length, Is.EqualTo(35));
#if !NAME_KEY_DROP
            Assert.That(legacyCode50.Length, Is.EqualTo(LegacyCatalogCode.MaxLength));
#endif
            Assert.That(normalName30.Length, Is.EqualTo(30));
            Assert.That(escapedName100.Length, Is.EqualTo(Zone.MaxZoneNameLength));
            Assert.That(escapedNameJsonBytes, Is.EqualTo(602), "100 code units each escaped as \\uXXXX (600 bytes) + 2 surrounding quotes = 602 bytes.");
        });
    }

    private static double[][] BuildConstantCoordinateRing(int pointCount, double lon, double lat)
    {
        var ring = new double[pointCount][];
        for (var i = 0; i < pointCount; i++)
        {
            ring[i] = [lon, lat];
        }

        return ring;
    }

    private async Task<(Guid OrchardId, Guid OwnerId)> SeedOrchardEnvelopeAsync(
        EnvelopeSpec spec,
        PayloadMode mode,
        CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var uniqueTag = Guid.NewGuid().ToString("N")[..10];
        var owner = User.Create(
            $"zm_{uniqueTag}",
            $"zm_{uniqueTag}@hqscare.com",
            "TestHash_NotUsedForLogin",
            "Zone Map Phase M Owner",
            "0901234567",
            Roles.OrchardOwner);

        var orchard = MemberOrchard.Create(
            $"Orchard {spec.Id} {mode} {uniqueTag}",
            "Ben Tre",
            approximateArea: 50000m,
            contactInformation: "0901234567",
            ownerId: owner.Id);

        // For Normal mode use positive Vietnam coordinates [106.00..106.95, 10.00..10.95].
        // For MeasuredStress mode use valid negative WGS84 coordinates [-109.95..-109.00, -23.95..-23.00]
        // so persisted SQL coordinates include negative signs and 3-digit integer longitudes.
        var originLon = mode == PayloadMode.Normal ? 106.00 : -109.95;
        var originLat = mode == PayloadMode.Normal ? 10.00 : -23.95;

        var orchardBoundary = Wgs84Factory.CreatePolygon([
            new Coordinate(originLon, originLat),
            new Coordinate(originLon + 0.95, originLat),
            new Coordinate(originLon + 0.95, originLat + 0.95),
            new Coordinate(originLon, originLat + 0.95),
            new Coordinate(originLon, originLat)
        ]);

        var updateBoundaryResult = orchard.UpdateBoundary(orchardBoundary);
        Assert.That(updateBoundaryResult.IsSuccess, Is.True);

        const int gridCols = 25;
        const double cellStep = 0.035; // 25 * 0.035 = 0.875 < 0.95

        var zones = new List<Zone>(spec.ZoneCount);

        for (var i = 0; i < spec.ZoneCount; i++)
        {
            ct.ThrowIfCancellationRequested();

            var col = i % gridCols;
            var row = i / gridCols;
            var centerX = originLon + 0.025 + (col * cellStep);
            var centerY = originLat + 0.025 + (row * cellStep);

            var polygon = CreateValidZonePolygonWithHoles(
                centerX,
                centerY,
                outerRadius: 0.012,
                spec.ExteriorRingPoints,
                spec.InteriorHoleCount,
                spec.PointsPerInteriorHole,
                roundTo7Decimals: mode == PayloadMode.Normal);

            Assert.Multiple(() =>
            {
                Assert.That(polygon.IsValid, Is.True, $"Zone polygon {i} in {spec.Id}/{mode} must be valid.");
                Assert.That(polygon.IsEmpty, Is.False);
                Assert.That(polygon.SRID, Is.EqualTo(Zone.SridWgs84));
                Assert.That(polygon.NumPoints, Is.EqualTo(spec.ExpectedPointsPerZone));
                Assert.That(polygon.NumInteriorRings, Is.EqualTo(spec.InteriorHoleCount));
                Assert.That(Zone.ValidateWithinOrchard(polygon, orchardBoundary).IsSuccess, Is.True);
            });

            var zoneName = mode == PayloadMode.Normal
                ? BuildNormalZoneName30(i + 1)
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
                : BuildEscapedStressZoneName100(i);
#else
                : BuildEscapedStressZoneName100();
#endif

            zones.Add(Zone.Create(orchard.Id, zoneName, polygon));
        }

        if (spec.ZoneCount <= 100)
        {
            for (var i = 0; i < zones.Count; i++)
            {
                var others = zones.Where((_, idx) => idx != i).Select(z => z.ZonePolygon);
                Assert.That(Zone.ValidateNoOverlap(zones[i].ZonePolygon, others).IsSuccess, Is.True);
            }
        }

        db.Users.Add(owner);
        db.MemberOrchards.Add(orchard);
        await db.Zones.AddRangeAsync(zones, ct);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"ORC_{uniqueTag}".Trim().ToUpperInvariant();
        for (var i = 0; i < zones.Count; i++)
        {
            var zoneCode = mode == PayloadMode.Normal
                ? $"ZN-{CreateDeterministicGuid(spec.ZoneCount, i + 1):N}"
                : BuildStressZoneCode50(i + 1);
            db.Entry(zones[i]).Property<string>("ZoneCode").CurrentValue = LegacyCatalogCode.Normalize(zoneCode);
        }
#endif

        await db.SaveChangesAsync(ct);

        return (orchard.Id, owner.Id);
    }

    private static Polygon CreateValidZonePolygonWithHoles(
        double centerX,
        double centerY,
        double outerRadius,
        int exteriorPoints,
        int holeCount,
        int pointsPerHole,
        bool roundTo7Decimals)
    {
        var shell = CreateEllipticalRing(
            centerX,
            centerY,
            outerRadius,
            outerRadius * 0.92,
            exteriorPoints,
            clockwise: false,
            roundTo7Decimals);

        LinearRing[] holes = new LinearRing[holeCount];
        if (holeCount == 1)
        {
            holes[0] = CreateEllipticalRing(
                centerX,
                centerY,
                outerRadius * 0.32,
                outerRadius * 0.30,
                pointsPerHole,
                clockwise: true,
                roundTo7Decimals);
        }
        else
        {
            var holeSpan = outerRadius * 0.50;
            var startX = centerX - (holeSpan / 2.0);
            var stepX = holeCount > 1 ? holeSpan / (holeCount - 1) : 0.0;
            var holeRadius = outerRadius * 0.16;

            for (var h = 0; h < holeCount; h++)
            {
                var hx = startX + (h * stepX);
                holes[h] = CreateEllipticalRing(
                    hx,
                    centerY,
                    holeRadius,
                    holeRadius * 0.92,
                    pointsPerHole,
                    clockwise: true,
                    roundTo7Decimals);
            }
        }

        return Wgs84Factory.CreatePolygon(shell, holes);
    }

    private static LinearRing CreateEllipticalRing(
        double cx,
        double cy,
        double rx,
        double ry,
        int totalPointsIncludingClosure,
        bool clockwise,
        bool roundTo7Decimals)
    {
        var distinctVertices = totalPointsIncludingClosure - 1;
        var coords = new Coordinate[totalPointsIncludingClosure];

        for (var i = 0; i < distinctVertices; i++)
        {
            var angle = 2.0 * Math.PI * i / distinctVertices;
            if (clockwise)
            {
                angle = -angle;
            }

            var x = cx + (rx * Math.Cos(angle)) + (roundTo7Decimals ? 0.0 : 1e-13 * ((i % 7) + 1));
            var y = cy + (ry * Math.Sin(angle)) + (roundTo7Decimals ? 0.0 : 1e-13 * ((i % 5) + 1));

            if (roundTo7Decimals)
            {
                x = Math.Round(x, 7, MidpointRounding.AwayFromZero);
                y = Math.Round(y, 7, MidpointRounding.AwayFromZero);
            }

            coords[i] = new Coordinate(x, y);
        }

        coords[distinctVertices] = new Coordinate(coords[0].X, coords[0].Y);
        return Wgs84Factory.CreateLinearRing(coords);
    }

    private static Guid CreateDeterministicGuid(int group, int index) =>
        Guid.Parse(
            string.Create(
                CultureInfo.InvariantCulture,
                $"{group:x8}-0000-4000-8000-{index:x12}"));

    private static string BuildNormalZoneName30(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"Phân khu sầu riêng Ri6 số {index:D4}");

    private static string BuildStressZoneCode50(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"ZN-LEGACY-STRESS-CODE-MAX-50-CHARS-SEQ-{index:D11}");

    private static string BuildEscapedStressZoneName100(int? ordinal = null)
    {
        // Keep each character escaped while making persisted stress names unique within the orchard.
        const string pattern = "<>&'Ấệ";
        var sb = new StringBuilder(Zone.MaxZoneNameLength);
        if (ordinal is int index)
        {
            const string alphabet = "<>&'";
            for (var digit = 0; digit < 5; digit++)
            {
                sb.Append(alphabet[index % alphabet.Length]);
                index /= alphabet.Length;
            }
        }

        while (sb.Length < Zone.MaxZoneNameLength)
        {
            sb.Append(pattern);
        }

        return sb.ToString(0, Zone.MaxZoneNameLength);
    }
}
