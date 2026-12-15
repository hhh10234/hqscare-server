using System.Globalization;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.ArchitectureTests.ParityGaps;

[TestFixture]
public sealed class SliceU1SpatialApiUnitParityGapTests
{
    private static readonly GeometryFactory GeometryFactory4326 = new(new PrecisionModel(), 4326);

    private static Type ResolveZoneMapPayloadBudgetGuardType() =>
        typeof(AssemblyMarker).Assembly.GetType("HQSCare.Api.Serialization.ZoneMapPayloadBudgetGuard", throwOnError: true)!;

    private static IZoneMapPayloadBudgetGuard CreateBudgetGuard(JsonOptions jsonOptions)
    {
        var guardType = ResolveZoneMapPayloadBudgetGuardType();
        return (IZoneMapPayloadBudgetGuard)Activator.CreateInstance(
            guardType,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            [Options.Create(jsonOptions)],
            null)!;
    }

    private static JsonSerializerOptions CreateEffectiveOptions(JsonOptions sourceOptions)
    {
        var source = sourceOptions.JsonSerializerOptions;
        return new JsonSerializerOptions(source)
        {
            Encoder = source.Encoder ?? JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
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

    private static ZoneResponse CreateSyntheticZone(
        Guid orchardId,
        int index,
        string zoneName,
        double[][][] coordinates)
    {
        var zoneId = Guid.Parse($"00000000-0000-0000-0000-{index.ToString("D12", CultureInfo.InvariantCulture)}");
        return new ZoneResponse(
            zoneId,
            orchardId,
            zoneName,
            new GeoJsonPolygon("Polygon", coordinates),
            "AAAAAAAAB9E=");
    }

    private static ZoneMapListResponse CreatePayloadWithExactUtf8Bytes(
        int targetBytes,
        JsonSerializerOptions serializerOptions,
        bool includeEscapedAndUnicodeContent)
    {
        var orchardId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var baseRing = CreateSyntheticRing(220);
        var items = new List<ZoneResponse>();
        var prefixName = includeEscapedAndUnicodeContent
            ? "Khu \"Buoi Da Xanh\" \\ DBSCL \t\n\u0001 — Phan khu mau"
            : "Zone-Standard-Payload-Item";

        var sampleSingle = new ZoneMapListResponse([CreateSyntheticZone(orchardId, 1, prefixName, baseRing)]);
        var sampleEmpty = new ZoneMapListResponse([]);
        var approxPerZoneBytes = JsonSerializer.SerializeToUtf8Bytes(sampleSingle, serializerOptions).Length
            - JsonSerializer.SerializeToUtf8Bytes(sampleEmpty, serializerOptions).Length;

        var initialCount = Math.Max(0, (targetBytes - 25_000) / Math.Max(1, approxPerZoneBytes));
        var index = 1;
        while (index <= initialCount)
        {
            items.Add(CreateSyntheticZone(orchardId, index, prefixName, baseRing));
            index++;
        }

        while (true)
        {
            var tailEmpty = CreateSyntheticZone(orchardId, index, string.Empty, baseRing);
            var probe = new ZoneMapListResponse([.. items, tailEmpty]);
            var probeBytes = JsonSerializer.SerializeToUtf8Bytes(probe, serializerOptions).Length;
            var diff = targetBytes - probeBytes;

            if (diff < 0 && items.Count > 0)
            {
                items.RemoveAt(items.Count - 1);
                continue;
            }

            if (diff <= 30_000)
            {
                Assert.That(diff, Is.GreaterThanOrEqualTo(0));
                items.Add(CreateSyntheticZone(orchardId, index, new string('A', diff), baseRing));
                var finalDto = new ZoneMapListResponse(items);
                var finalBytes = JsonSerializer.SerializeToUtf8Bytes(finalDto, serializerOptions).Length;
                Assert.That(finalBytes, Is.EqualTo(targetBytes));
                return finalDto;
            }

            items.Add(CreateSyntheticZone(orchardId, index, prefixName, baseRing));
            index++;
        }
    }

    [TestCase(ZoneMapReadPolicy.MaxUtf8ResponseBytes - 1, true)]
    [TestCase(ZoneMapReadPolicy.MaxUtf8ResponseBytes, true)]
    [TestCase(ZoneMapReadPolicy.MaxUtf8ResponseBytes + 1, false)]
    public void UT_OBZ_039_ZoneMapPayloadBudgetGuard_WithDefaultJsonOptions_WithoutDi_ShouldEnforceExactByteBoundaries(
        int targetUtf8Bytes,
        bool expectedSuccess)
    {
        var defaultOptions = new JsonOptions();
        var effectiveOptions = CreateEffectiveOptions(defaultOptions);
        var guard = CreateBudgetGuard(defaultOptions);
        var payload = CreatePayloadWithExactUtf8Bytes(
            targetUtf8Bytes,
            effectiveOptions,
            includeEscapedAndUnicodeContent: false);

        var result = guard.EnsureWithinBudget(payload, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(defaultOptions.JsonSerializerOptions.Encoder, Is.Null);
            Assert.That(result.IsSuccess, Is.EqualTo(expectedSuccess));
            if (expectedSuccess)
            {
                Assert.That(result.Error, Is.EqualTo(Error.None));
            }
            else
            {
                Assert.That(result.Error, Is.EqualTo(ZoneErrors.MapReadLimitExceeded));
                Assert.That(result.Error.Code, Is.EqualTo("Zone.MapReadLimitExceeded"));
                Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
            }
        });
    }

    [Test]
    public void UT_OBZ_039_ZoneMapPayloadBudgetGuard_WithStrictPresentationOptionsAndContractGuards_ShouldBehaveDeterministically()
    {
        var guardType = ResolveZoneMapPayloadBudgetGuardType();
        var strictOptions = new JsonOptions();
        strictOptions.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        strictOptions.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        strictOptions.JsonSerializerOptions.NumberHandling = JsonNumberHandling.Strict;

        var effectiveOptions = CreateEffectiveOptions(strictOptions);
        var guard = CreateBudgetGuard(strictOptions);

        var atLimit = CreatePayloadWithExactUtf8Bytes(
            ZoneMapReadPolicy.MaxUtf8ResponseBytes,
            effectiveOptions,
            includeEscapedAndUnicodeContent: true);
        var aboveLimit = CreatePayloadWithExactUtf8Bytes(
            ZoneMapReadPolicy.MaxUtf8ResponseBytes + 1,
            effectiveOptions,
            includeEscapedAndUnicodeContent: true);

        var okResult = guard.EnsureWithinBudget(atLimit, CancellationToken.None);
        var failResult = guard.EnsureWithinBudget(aboveLimit, CancellationToken.None);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var streamType = guardType.GetNestedType("BoundedByteCountingStream", BindingFlags.NonPublic)!;
        using var overflowStream = (Stream)Activator.CreateInstance(
            streamType,
            long.MaxValue,
            CancellationToken.None)!;
        var totalBytesField = streamType.GetField("_totalBytes", BindingFlags.Instance | BindingFlags.NonPublic)!;
        totalBytesField.SetValue(overflowStream, long.MaxValue - 2);

        Assert.Multiple(() =>
        {
            Assert.That(okResult.IsSuccess, Is.True);
            Assert.That(failResult.IsFailure, Is.True);
            Assert.That(failResult.Error, Is.EqualTo(ZoneErrors.MapReadLimitExceeded));

            Assert.Throws<ArgumentNullException>(() => guard.EnsureWithinBudget(null!));
            Assert.Throws<OperationCanceledException>(() =>
                guard.EnsureWithinBudget(new ZoneMapListResponse([]), cts.Token));
            Assert.Throws<OverflowException>(() => overflowStream.Write([1, 2, 3, 4]));

            var ctor = guardType.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)[0];
            var ctorEx = Assert.Throws<TargetInvocationException>(() =>
                ctor.Invoke([null]));
            Assert.That(ctorEx!.InnerException, Is.TypeOf<ArgumentNullException>());
        });
    }

    [TestCase(double.NaN, 10.02, 105.74, 10.04)]
    [TestCase(105.72, double.NaN, 105.74, 10.04)]
    [TestCase(double.PositiveInfinity, 10.02, 105.74, 10.04)]
    [TestCase(105.72, double.NegativeInfinity, 105.74, 10.04)]
    [TestCase(105.72, 10.02, double.NegativeInfinity, 10.04)]
    [TestCase(105.72, 10.02, 105.74, double.PositiveInfinity)]
    public async Task UT_PLR_045_GeodeticDistanceCalculator_WithNonFiniteLineStringCoordinates_ShouldReturnFailure(
        double lon1,
        double lat1,
        double lon2,
        double lat2)
    {
        var calculator = new GeodeticDistanceCalculator();
        var line = GeometryFactory4326.CreateLineString([
            new Coordinate(lon1, lat1),
            new Coordinate(lon2, lat2)
        ]);
        var point = GeometryFactory4326.CreatePoint(new Coordinate(105.73, 10.03));

        var result = await calculator.CalculateDistancesAsync(line, [(Guid.NewGuid(), 1, point)]);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));
            Assert.That(result.Error.Code, Is.EqualTo("PlantingRow.DistanceCalculationFailed"));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Failure));
        });
    }

    [TestCase(double.NaN, 10.03)]
    [TestCase(105.73, double.NaN)]
    [TestCase(double.PositiveInfinity, 10.03)]
    [TestCase(double.NegativeInfinity, 10.03)]
    [TestCase(105.73, double.PositiveInfinity)]
    [TestCase(105.73, double.NegativeInfinity)]
    public async Task UT_PLR_045_GeodeticDistanceCalculator_WithNonFinitePositionCoordinates_ShouldReturnFailure(
        double lon,
        double lat)
    {
        var calculator = new GeodeticDistanceCalculator();
        var line = GeometryFactory4326.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var point = GeometryFactory4326.CreatePoint(new Coordinate(lon, lat));

        var result = await calculator.CalculateDistancesAsync(line, [(Guid.NewGuid(), 24, point)]);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));
            Assert.That(result.Error.Code, Is.EqualTo("PlantingRow.DistanceCalculationFailed"));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Failure));
        });
    }

    [Test]
    public void UT_PLR_045_GeodeticDistanceCalculator_CreateChild_WithDegenerateAndSubEpsilonIntervals_ShouldFail()
    {
        var point = new GeodeticDistanceCalculator.GeoPoint(105.73, 10.03);
        var segment = GeodeticDistanceCalculator.CalculatorSegment.Create(
            new GeodeticDistanceCalculator.GeoPoint(105.72, 10.02),
            new GeodeticDistanceCalculator.GeoPoint(105.74, 10.04));

        var degenerate = GeodeticDistanceCalculator.CreateChild(point, segment, 0, 0.5, 0.5, 1);
        var subEpsilon = GeodeticDistanceCalculator.CreateChild(point, segment, 0, 0.5, Math.BitIncrement(0.5), 1);

        Assert.Multiple(() =>
        {
            Assert.That(degenerate.IsFailure, Is.True);
            Assert.That(degenerate.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));

            Assert.That(subEpsilon.IsFailure, Is.True);
            Assert.That(subEpsilon.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));
        });
    }
}
