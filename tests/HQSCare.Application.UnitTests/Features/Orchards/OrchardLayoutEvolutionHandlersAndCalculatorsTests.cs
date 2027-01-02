using System.IO.Compression;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropSeasons.Commands.CloseCropSeason;
using HQSCare.Application.Features.Orchards.Commands.AutoGenerateZoneLayout;
using HQSCare.Application.Features.Orchards.Commands.ClearRowPlantPositions;
using HQSCare.Application.Features.Orchards.Commands.CopyLayoutFromVersion;
using HQSCare.Application.Features.Orchards.Commands.CreateOrchardLayoutVersion;
using HQSCare.Application.Features.Orchards.Commands.DeleteOrchardLayoutVersion;
using HQSCare.Application.Features.Orchards.Commands.DeletePlantPosition;
using HQSCare.Application.Features.Orchards.Commands.RelocateOrchard;
using HQSCare.Application.Features.Orchards.Commands.UpdateOrchardLayoutVersion;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Application.Features.Orchards.Queries.GetOrchardLayoutVersionById;
using HQSCare.Application.Features.Orchards.Queries.GetOrchardLayoutVersions;
using HQSCare.Application.Features.Orchards.Queries.PreviewAutoGenerateZoneLayout;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.CropSeasons.Validation;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public sealed class OrchardLayoutEvolutionHandlersAndCalculatorsTests
{
    private static readonly byte[] RowVersionBytes = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly string ValidRowVersion = Convert.ToBase64String(RowVersionBytes);
    private static readonly string OtherRowVersion = Convert.ToBase64String([8, 7, 6, 5, 4, 3, 2, 1]);
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 5, 4, 30, 0, TimeSpan.Zero);

    private static void SetProperty<TEntity>(TEntity entity, string propertyName, object? value) =>
        typeof(TEntity).GetProperty(propertyName)!.SetValue(entity, value);

    private static void SetRowVersion<TEntity>(TEntity entity, byte[]? bytes = null) =>
        SetProperty(entity, "RowVersion", bytes ?? [.. RowVersionBytes]);

    private static Polygon CreateMetricRectWgs84(double centerLon, double centerLat, double widthMeters, double heightMeters)
    {
        var metersPerDegLon = OrchardSpatialTransformHelper.ComputeMetersPerDegreeLongitude(centerLat);
        var halfW = widthMeters * 0.5;
        var halfH = heightMeters * 0.5;

        var c1 = OrchardSpatialTransformHelper.ToWgs84Coordinate(-halfW, -halfH, centerLon, centerLat, metersPerDegLon);
        var c2 = OrchardSpatialTransformHelper.ToWgs84Coordinate(halfW, -halfH, centerLon, centerLat, metersPerDegLon);
        var c3 = OrchardSpatialTransformHelper.ToWgs84Coordinate(halfW, halfH, centerLon, centerLat, metersPerDegLon);
        var c4 = OrchardSpatialTransformHelper.ToWgs84Coordinate(-halfW, halfH, centerLon, centerLat, metersPerDegLon);

        return OrchardSpatialTransformHelper.Wgs84Factory.CreatePolygon([c1, c2, c3, c4, c1.Copy()]);
    }

    private static (MemberOrchard Orchard, Zone Zone, PlantingRow Row) CreateHierarchy(
        Guid ownerId,
        double centerLon = 106.7000,
        double centerLat = 10.7700,
        double widthMeters = 100.0,
        double heightMeters = 60.0)
    {
        var orchard = MemberOrchard.Create("Test Orchard", "Dong Nai");
        orchard.AssignOwner(ownerId);
        orchard.UpdateBoundary(CreateMetricRectWgs84(centerLon, centerLat, widthMeters + 40.0, heightMeters + 40.0));
        SetRowVersion(orchard);

        var zone = Zone.Create(orchard.Id, "Zone A", CreateMetricRectWgs84(centerLon, centerLat, widthMeters, heightMeters));
        SetProperty(zone, nameof(Zone.MemberOrchard), orchard);
        SetRowVersion(zone);

        var metersPerDegLon = OrchardSpatialTransformHelper.ComputeMetersPerDegreeLongitude(centerLat);
        var p1 = OrchardSpatialTransformHelper.ToWgs84Coordinate(-widthMeters * 0.25, 0.0, centerLon, centerLat, metersPerDegLon);
        var p2 = OrchardSpatialTransformHelper.ToWgs84Coordinate(widthMeters * 0.25, 0.0, centerLon, centerLat, metersPerDegLon);
        var rowLine = OrchardSpatialTransformHelper.Wgs84Factory.CreateLineString([p1, p2]);
        var row = PlantingRow.Create(zone.Id, "Row 1", rowLine);
        SetRowVersion(row);

        return (orchard, zone, row);
    }

    private static PlantPosition CreatePosition(Guid rowId, int code, double lon, double lat)
    {
        var pos = PlantPosition.Create(
            rowId,
            code,
            OrchardSpatialTransformHelper.Wgs84Factory.CreatePoint(new Coordinate(lon, lat)));
        SetRowVersion(pos);
        return pos;
    }

    private static AutoGenerateZoneLayoutCommandHandler CreateAutoGenerateHandler(
        FakeMemberOrchardRepository orchardRepo,
        FakeZoneRepository zoneRepo,
        FakePlantingRowRepository rowRepo,
        FakePlantPositionRepository posRepo,
        FakeChangeHistoryRepository historyRepo,
        FakeCurrentUser currentUser,
        TimeProvider timeProvider) =>
#if NAME_KEY_DROP
        new(orchardRepo, zoneRepo, rowRepo, posRepo, historyRepo, currentUser, timeProvider);
#else
        new(orchardRepo, zoneRepo, rowRepo, rowRepo, posRepo, historyRepo, currentUser, timeProvider);
#endif

    private static CopyLayoutFromVersionCommandHandler CreateCopyLayoutHandler(
        FakeMemberOrchardRepository orchardRepo,
        FakeZoneRepository zoneRepo,
        FakePlantingRowRepository rowRepo,
        FakePlantPositionRepository posRepo,
        FakeOrchardLayoutVersionRepository versionRepo,
        FakeChangeHistoryRepository historyRepo,
        FakeCurrentUser currentUser,
        TimeProvider timeProvider) =>
#if NAME_KEY_DROP
        new(orchardRepo, zoneRepo, rowRepo, posRepo, versionRepo, historyRepo, currentUser, timeProvider);
#else
        new(orchardRepo, zoneRepo, rowRepo, rowRepo, posRepo, versionRepo, historyRepo, currentUser, timeProvider);
#endif

    private static CropSeason CreateValidCropSeason(Zone zone, DateOnly startDate)
    {
        var orchardId = zone.MemberOrchardId;
        var varietyId = Guid.NewGuid();
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, startDate, 1).Value;
        var lifecycleStage = baseline.AddLifecycleStage(10, "Production").Value;
        var seasonalStage = lifecycleStage.AddSeasonalStage(10, "Flowering").Value;
        seasonalStage.AddCareAction("Watering", CareActionRecurrence.Recurring, 7, null);

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lifecycleStage.Id,
            baseline.Id,
            seasonalStage.Id,
            "Season 2026",
            startDate,
            null,
            baseline,
            zone).Value;

        SetRowVersion(season);
        return season;
    }

    // -------------------------------------------------------------------------
    // Group A — Hybrid Delete & Clear Row Positions
    // -------------------------------------------------------------------------

    [Test]
    public async Task DeletePlantPosition_WhenPositionHasNoPlants_HardDeletesAndRecordsHistory()
    {
        var ownerId = Guid.NewGuid();
        var (orchard, zone, row) = CreateHierarchy(ownerId);
        var pos1 = CreatePosition(row.Id, 1, 106.6999, 10.7700);
        var pos2 = CreatePosition(row.Id, 2, 106.7001, 10.7700);

        var orchardRepo = new FakeMemberOrchardRepository { Orchards = { orchard } };
        var zoneRepo = new FakeZoneRepository { Zones = { zone } };
        var rowRepo = new FakePlantingRowRepository { PlantingRows = { row } };
        var posRepo = new FakePlantPositionRepository { Positions = { pos1, pos2 } };
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new DeletePlantPositionCommandHandler(
            orchardRepo,
            zoneRepo,
            rowRepo,
            posRepo,
            plantRepo,
            historyRepo,
            new FakeCurrentUser(ownerId),
            new FakeTimeProvider(FixedNow));

        var result = await handler.Handle(
            new DeletePlantPositionCommand(orchard.Id, zone.Id, row.Id, pos1.Id, ValidRowVersion),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.PositionId, Is.EqualTo(pos1.Id));
            Assert.That(result.Value.DeletionMode, Is.EqualTo("HardDeleted"));
            Assert.That(result.Value.RemainingPositionCount, Is.EqualTo(1));
            Assert.That(posRepo.Positions.Select(p => p.Id), Is.EquivalentTo((Guid[])[pos2.Id]));
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task DeletePlantPosition_WhenPositionHasHistoricalPlant_SoftDeletesAndPreservesEntity()
    {
        var ownerId = Guid.NewGuid();
        var (orchard, zone, row) = CreateHierarchy(ownerId);
        var pos = CreatePosition(row.Id, 1, 106.7000, 10.7700);
        var deadPlant = Plant.CreateHistorical(
            pos.Id,
            Guid.NewGuid(),
            new DateOnly(2025, 1, 10),
            PlantLifecycleStatus.Dead,
            new DateOnly(2026, 1, 15),
            new DateOnly(2026, 12, 5),
            "Storm damage").Value;

        var orchardRepo = new FakeMemberOrchardRepository { Orchards = { orchard } };
        var zoneRepo = new FakeZoneRepository { Zones = { zone } };
        var rowRepo = new FakePlantingRowRepository { PlantingRows = { row } };
        var posRepo = new FakePlantPositionRepository { Positions = { pos } };
        var plantRepo = new FakePlantRepository { Plants = { deadPlant } };
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new DeletePlantPositionCommandHandler(
            orchardRepo,
            zoneRepo,
            rowRepo,
            posRepo,
            plantRepo,
            historyRepo,
            new FakeCurrentUser(ownerId),
            new FakeTimeProvider(FixedNow));

        var result = await handler.Handle(
            new DeletePlantPositionCommand(orchard.Id, zone.Id, row.Id, pos.Id, ValidRowVersion),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.DeletionMode, Is.EqualTo("SoftDeleted"));
            Assert.That(result.Value.RemainingPositionCount, Is.EqualTo(0));
            Assert.That(pos.IsDeleted, Is.True);
            Assert.That(pos.DeletedAt, Is.EqualTo(FixedNow));
            Assert.That(posRepo.Positions, Has.Count.EqualTo(1));
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task DeletePlantPosition_WhenActivePlantOrInactiveOrchardOrStaleVersion_ReturnsExpectedFailure()
    {
        var ownerId = Guid.NewGuid();
        var (orchard, zone, row) = CreateHierarchy(ownerId);
        var pos = CreatePosition(row.Id, 1, 106.7000, 10.7700);
        var activePlant = Plant.Create(pos.Id, Guid.NewGuid(), new DateOnly(2026, 1, 10), new DateOnly(2026, 12, 5)).Value;

        var orchardRepo = new FakeMemberOrchardRepository { Orchards = { orchard } };
        var zoneRepo = new FakeZoneRepository { Zones = { zone } };
        var rowRepo = new FakePlantingRowRepository { PlantingRows = { row } };
        var posRepo = new FakePlantPositionRepository { Positions = { pos } };
        var plantRepo = new FakePlantRepository { Plants = { activePlant } };
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new DeletePlantPositionCommandHandler(
            orchardRepo,
            zoneRepo,
            rowRepo,
            posRepo,
            plantRepo,
            historyRepo,
            new FakeCurrentUser(ownerId),
            new FakeTimeProvider(FixedNow));

        var activeConflict = await handler.Handle(
            new DeletePlantPositionCommand(orchard.Id, zone.Id, row.Id, pos.Id, ValidRowVersion),
            CancellationToken.None);

        var concurrencyConflict = await handler.Handle(
            new DeletePlantPositionCommand(orchard.Id, zone.Id, row.Id, pos.Id, OtherRowVersion),
            CancellationToken.None);

        orchard.Deactivate("Maintenance");
        var inactiveResult = await handler.Handle(
            new DeletePlantPositionCommand(orchard.Id, zone.Id, row.Id, pos.Id, ValidRowVersion),
            CancellationToken.None);

        var wrongOwnerResult = await new DeletePlantPositionCommandHandler(
                orchardRepo,
                zoneRepo,
                rowRepo,
                posRepo,
                plantRepo,
                historyRepo,
                new FakeCurrentUser(Guid.NewGuid()),
                new FakeTimeProvider(FixedNow))
            .Handle(new DeletePlantPositionCommand(orchard.Id, zone.Id, row.Id, pos.Id, ValidRowVersion), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(activeConflict.Error, Is.EqualTo(PlantPositionErrors.CannotDeleteWithActivePlant));
            Assert.That(concurrencyConflict.Error, Is.EqualTo(PlantPositionErrors.ConcurrencyConflict));
            Assert.That(inactiveResult.Error, Is.EqualTo(MemberOrchardErrors.OrchardInactive));
            Assert.That(wrongOwnerResult.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
        });
    }

    [Test]
    public async Task ClearRowPlantPositions_WithMixedCleanAndHistoricalPositions_HybridDeletesAndClearsRow()
    {
        var ownerId = Guid.NewGuid();
        var (orchard, zone, row) = CreateHierarchy(ownerId);
        var clean1 = CreatePosition(row.Id, 1, 106.6998, 10.7700);
        var clean2 = CreatePosition(row.Id, 2, 106.7000, 10.7700);
        var historical = CreatePosition(row.Id, 3, 106.7002, 10.7700);

        var removedPlant = Plant.CreateHistorical(
            historical.Id,
            Guid.NewGuid(),
            new DateOnly(2025, 1, 10),
            PlantLifecycleStatus.Removed,
            new DateOnly(2026, 2, 1),
            new DateOnly(2026, 12, 5),
            "Relocated").Value;
        SetProperty(removedPlant, nameof(Plant.PlantPosition), historical);

        var orchardRepo = new FakeMemberOrchardRepository { Orchards = { orchard } };
        var zoneRepo = new FakeZoneRepository { Zones = { zone } };
        var rowRepo = new FakePlantingRowRepository { PlantingRows = { row } };
        var posRepo = new FakePlantPositionRepository { Positions = { clean1, clean2, historical } };
        var plantRepo = new FakePlantRepository { Plants = { removedPlant } };
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new ClearRowPlantPositionsCommandHandler(
            orchardRepo,
            zoneRepo,
            rowRepo,
            posRepo,
            plantRepo,
            historyRepo,
            new FakeCurrentUser(ownerId),
            new FakeTimeProvider(FixedNow));

        var result = await handler.Handle(
            new ClearRowPlantPositionsCommand(orchard.Id, zone.Id, row.Id, ValidRowVersion),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.RowId, Is.EqualTo(row.Id));
            Assert.That(result.Value.DeletedCount, Is.EqualTo(3));
            Assert.That(result.Value.RowVersion, Is.EqualTo(ValidRowVersion));
            Assert.That(posRepo.Positions, Has.Count.EqualTo(1));
            Assert.That(posRepo.Positions[0].Id, Is.EqualTo(historical.Id));
            Assert.That(historical.IsDeleted, Is.True);
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(3));
        });
    }

    [Test]
    public async Task ClearRowPlantPositions_WhenRowHasActivePlantOrEmptyOrStale_BehavesAsSpecified()
    {
        var ownerId = Guid.NewGuid();
        var (orchard, zone, row) = CreateHierarchy(ownerId);
        var pos = CreatePosition(row.Id, 1, 106.7000, 10.7700);
        var activePlant = Plant.Create(pos.Id, Guid.NewGuid(), new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 5)).Value;
        SetProperty(activePlant, nameof(Plant.PlantPosition), pos);

        var orchardRepo = new FakeMemberOrchardRepository { Orchards = { orchard } };
        var zoneRepo = new FakeZoneRepository { Zones = { zone } };
        var rowRepo = new FakePlantingRowRepository { PlantingRows = { row } };
        var posRepo = new FakePlantPositionRepository { Positions = { pos } };
        var plantRepo = new FakePlantRepository { Plants = { activePlant } };
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new ClearRowPlantPositionsCommandHandler(
            orchardRepo,
            zoneRepo,
            rowRepo,
            posRepo,
            plantRepo,
            historyRepo,
            new FakeCurrentUser(ownerId),
            new FakeTimeProvider(FixedNow));

        var activeConflict = await handler.Handle(
            new ClearRowPlantPositionsCommand(orchard.Id, zone.Id, row.Id, ValidRowVersion),
            CancellationToken.None);

        var staleConflict = await handler.Handle(
            new ClearRowPlantPositionsCommand(orchard.Id, zone.Id, row.Id, OtherRowVersion),
            CancellationToken.None);

        posRepo.Positions.Clear();
        plantRepo.Plants.Clear();
        var emptyResult = await handler.Handle(
            new ClearRowPlantPositionsCommand(orchard.Id, zone.Id, row.Id, ValidRowVersion),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(activeConflict.Error, Is.EqualTo(PlantPositionErrors.CannotClearRowWithActivePlants));
            Assert.That(staleConflict.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            Assert.That(emptyResult.IsSuccess, Is.True);
            Assert.That(emptyResult.Value.DeletedCount, Is.EqualTo(0));
        });
    }

    // -------------------------------------------------------------------------
    // Group B — OrchardSpatialTransformHelper & RelocateOrchard
    // -------------------------------------------------------------------------

    [Test]
    public void OrchardSpatialTransformHelper_AffineTranslation_PreservesMetricShapeAndMicroSnapsWithinTolerance()
    {
        var sourcePoly = CreateMetricRectWgs84(106.7000, 10.7700, 120.0, 80.0);
        var originArea = OrchardSpatialTransformHelper.ComputeApproximateAreaSquareMeters(sourcePoly);

        var affine = OrchardSpatialTransformHelper.CreateAffineTranslation(
            106.7000,
            10.7700,
            105.8500,
            21.0200).Value;

        var relocatedBoundary = OrchardSpatialTransformHelper.TransformPolygonAndSnap(
            sourcePoly,
            affine,
            null,
            MemberOrchardErrors.InvalidBoundaryGeometry).Value;
        var relocatedArea = OrchardSpatialTransformHelper.ComputeApproximateAreaSquareMeters(relocatedBoundary);

        var envelope = relocatedBoundary.EnvelopeInternal;
        var subNanodegPointOutside = OrchardSpatialTransformHelper.Wgs84Factory.CreatePoint(
            new Coordinate(envelope.MaxX + 5e-10, relocatedBoundary.Centroid.Y));
        var farPointOutside = OrchardSpatialTransformHelper.Wgs84Factory.CreatePoint(
            new Coordinate(envelope.MaxX + 1e-4, relocatedBoundary.Centroid.Y));

        var snappedSuccess = OrchardSpatialTransformHelper.TrySnapPointToContainer(subNanodegPointOutside, relocatedBoundary, out var snappedPoint);
        var snappedFail = OrchardSpatialTransformHelper.TrySnapPointToContainer(farPointOutside, relocatedBoundary, out _);

        var invalidLatResult = OrchardSpatialTransformHelper.CreateAffineTranslation(106.7, 10.77, 106.7, 89.9999);

        Assert.Multiple(() =>
        {
            Assert.That(Math.Abs(relocatedArea - originArea) / originArea, Is.LessThan(0.01));
            Assert.That(snappedSuccess, Is.True);
            Assert.That(relocatedBoundary.Covers(snappedPoint), Is.True);
            Assert.That(snappedFail, Is.False);
            Assert.That(invalidLatResult.Error, Is.EqualTo(MemberOrchardErrors.InvalidBoundaryGeometry));
        });
    }

    [Test]
    public async Task RelocateOrchard_WhenValid_CapturesPreRelocateVersionAndShiftsHierarchyAtomically()
    {
        var ownerId = Guid.NewGuid();
        var (orchard, zone, row) = CreateHierarchy(ownerId, 106.7000, 10.7700, 100.0, 60.0);
        var pos1 = CreatePosition(row.Id, 1, 106.6998, 10.7700);
        var pos2 = CreatePosition(row.Id, 2, 106.7002, 10.7700);
        row.AddPosition(pos1);
        row.AddPosition(pos2);

        var orchardRepo = new FakeMemberOrchardRepository { Orchards = { orchard } };
        var zoneRepo = new FakeZoneRepository { Zones = { zone } };
        var rowRepo = new FakePlantingRowRepository { PlantingRows = { row } };
        var versionRepo = new FakeOrchardLayoutVersionRepository();
        var snapshotService = new FakeOrchardLayoutSnapshotService(versionRepo);
        var historyRepo = new FakeChangeHistoryRepository();

        var targetCenter = new PositionCoordinates(108.4500, 11.9400);
        var handler = new RelocateOrchardCommandHandler(
            orchardRepo,
            zoneRepo,
            rowRepo,
            snapshotService,
            historyRepo,
            new FakeCurrentUser(ownerId),
            new FakeTimeProvider(FixedNow));

        var result = await handler.Handle(
            new RelocateOrchardCommand(orchard.Id, targetCenter, ValidRowVersion),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.RelocatedZoneCount, Is.EqualTo(1));
            Assert.That(result.Value.RelocatedRowCount, Is.EqualTo(1));
            Assert.That(result.Value.RelocatedPositionCount, Is.EqualTo(2));
            Assert.That(result.Value.CapturedPreRelocateVersionId, Is.Not.Null);
            Assert.That(versionRepo.Versions, Has.Count.EqualTo(1));
            Assert.That(versionRepo.Versions[0].SourceType, Is.EqualTo(OrchardLayoutVersion.SourceTypeAutoBeforeRelocate));
            Assert.That(orchard.Boundary!.Centroid.X, Is.EqualTo(targetCenter.Longitude).Within(1e-5));
            Assert.That(orchard.Boundary!.Centroid.Y, Is.EqualTo(targetCenter.Latitude).Within(1e-5));
            Assert.That(orchard.Boundary.Covers(zone.ZonePolygon), Is.True);
            Assert.That(zone.ZonePolygon.Covers(row.RowLineGeometry), Is.True);
            Assert.That(zone.ZonePolygon.Covers(pos1.Coordinates), Is.True);
            Assert.That(zone.ZonePolygon.Covers(pos2.Coordinates), Is.True);
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(5)); // orchard + zone + row + 2 positions
        });
    }

    [Test]
    public async Task RelocateOrchard_WhenBoundaryConflicts_DoesNotStageSnapshotOrMutateHierarchy()
    {
        var ownerId = Guid.NewGuid();
        var (orchard, zone, row) = CreateHierarchy(ownerId, 106.7, 10.77, 100.0, 60.0);
        var (other, _, _) = CreateHierarchy(Guid.NewGuid(), 108.45, 11.94, 200.0, 120.0);
        var boundaryBefore = orchard.Boundary;
        var zoneBefore = zone.ZonePolygon;
        var rowBefore = row.RowLineGeometry;
        var versions = new FakeOrchardLayoutVersionRepository();
        var history = new FakeChangeHistoryRepository();
        var handler = new RelocateOrchardCommandHandler(
            new FakeMemberOrchardRepository { Orchards = { orchard, other } },
            new FakeZoneRepository { Zones = { zone } },
            new FakePlantingRowRepository { PlantingRows = { row } },
            new FakeOrchardLayoutSnapshotService(versions), history,
            new FakeCurrentUser(ownerId), new FakeTimeProvider(FixedNow));

        var result = await handler.Handle(new RelocateOrchardCommand(
            orchard.Id, new PositionCoordinates(108.45, 11.94), ValidRowVersion), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.BoundaryOverlapsAnotherOrchard));
            Assert.That(versions.Versions, Is.Empty);
            Assert.That(history.Histories, Is.Empty);
            Assert.That(orchard.Boundary, Is.SameAs(boundaryBefore));
            Assert.That(zone.ZonePolygon, Is.SameAs(zoneBefore));
            Assert.That(row.RowLineGeometry, Is.SameAs(rowBefore));
        });
    }

    [Test]
    public async Task RelocateOrchard_WhenMissingBoundaryInactiveOrStale_ReturnsExpectedErrors()
    {
        var ownerId = Guid.NewGuid();
        var orchardWithoutBoundary = MemberOrchard.Create("No Boundary Orchard", "Can Tho");
        orchardWithoutBoundary.AssignOwner(ownerId);
        SetRowVersion(orchardWithoutBoundary);

        var (activeOrchard, _, _) = CreateHierarchy(ownerId);
        var orchardRepo = new FakeMemberOrchardRepository { Orchards = { orchardWithoutBoundary, activeOrchard } };

        var handler = new RelocateOrchardCommandHandler(
            orchardRepo,
            new FakeZoneRepository(),
            new FakePlantingRowRepository(),
            new FakeOrchardLayoutSnapshotService(),
            new FakeChangeHistoryRepository(),
            new FakeCurrentUser(ownerId),
            new FakeTimeProvider(FixedNow));

        var noBoundary = await handler.Handle(
            new RelocateOrchardCommand(orchardWithoutBoundary.Id, new PositionCoordinates(106.7, 10.7), ValidRowVersion),
            CancellationToken.None);

        var concurrencyConflict = await handler.Handle(
            new RelocateOrchardCommand(activeOrchard.Id, new PositionCoordinates(106.8, 10.8), OtherRowVersion),
            CancellationToken.None);

        activeOrchard.Deactivate("Paused");
        var inactiveResult = await handler.Handle(
            new RelocateOrchardCommand(activeOrchard.Id, new PositionCoordinates(106.8, 10.8), ValidRowVersion),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(noBoundary.Error, Is.EqualTo(MemberOrchardErrors.BoundaryRequiredForRelocation));
            Assert.That(concurrencyConflict.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            Assert.That(inactiveResult.Error, Is.EqualTo(MemberOrchardErrors.OrchardInactive));
        });
    }

    // -------------------------------------------------------------------------
    // Group C — ZoneAutoLayoutCalculator & AutoGenerate Preview/Commit
    // -------------------------------------------------------------------------

    private sealed record AutoLayoutParams(
        Guid OrchardId,
        Guid ZoneId,
        string DirectionMode,
        int? ReferenceEdgeIndex,
        double? BearingDegrees,
        string RowSizingMode,
        int? RowCount,
        double? RowSpacingMeters,
        string PositionSizingMode,
        int? PositionsPerRow,
        double? PlantSpacingMeters,
        double BoundaryMarginMeters,
        string? RowNamePrefix,
        string? ZoneRowVersion) : IAutoGenerateZoneLayoutParameters;

    [Test]
    public void ZoneAutoLayoutCalculator_SupportsAllModesAndEnforcesPolygonContainmentAndBudgets()
    {
        var zonePolygon = CreateMetricRectWgs84(106.7000, 10.7700, 80.0, 40.0);

        var byCountAndLongest = ZoneAutoLayoutCalculator.Calculate(
            zonePolygon,
            new AutoLayoutParams(Guid.NewGuid(), Guid.NewGuid(), "LongestZoneEdge", null, null, "ByCount", 4, null, "ByCountPerRow", 5, null, 2.0, "Bed", null));

        var byEdgeAndSpacing = ZoneAutoLayoutCalculator.Calculate(
            zonePolygon,
            new AutoLayoutParams(Guid.NewGuid(), Guid.NewGuid(), "ZoneEdgeIndex", 1, null, "BySpacing", null, 5.0, "BySpacing", null, 4.0, 2.0, null, null));

        var byCustomBearingNone = ZoneAutoLayoutCalculator.Calculate(
            zonePolygon,
            new AutoLayoutParams(Guid.NewGuid(), Guid.NewGuid(), "CustomBearing", null, 45.0, "ByCount", 3, null, "None", null, null, 2.0, "Diag", null));

        var invalidEdgeIndex = ZoneAutoLayoutCalculator.Calculate(
            zonePolygon,
            new AutoLayoutParams(Guid.NewGuid(), Guid.NewGuid(), "ZoneEdgeIndex", 99, null, "ByCount", 2, null, "None", null, null, 1.0, null, null));

        var insufficientArea = ZoneAutoLayoutCalculator.Calculate(
            zonePolygon,
            new AutoLayoutParams(Guid.NewGuid(), Guid.NewGuid(), "LongestZoneEdge", null, null, "ByCount", 2, null, "None", null, null, 25.0, null, null));

        var rowsBudgetExceeded = ZoneAutoLayoutCalculator.Calculate(
            zonePolygon,
            new AutoLayoutParams(Guid.NewGuid(), Guid.NewGuid(), "LongestZoneEdge", null, null, "ByCount", 201, null, "None", null, null, 1.0, null, null));

        var positionsBudgetExceeded = ZoneAutoLayoutCalculator.Calculate(
            zonePolygon,
            new AutoLayoutParams(Guid.NewGuid(), Guid.NewGuid(), "LongestZoneEdge", null, null, "ByCount", 11, null, "ByCountPerRow", 500, null, 1.0, null, null));

        Assert.Multiple(() =>
        {
            Assert.That(byCountAndLongest.IsSuccess, Is.True);
            Assert.That(byCountAndLongest.Value.TotalRowCount, Is.EqualTo(4));
            Assert.That(byCountAndLongest.Value.TotalPositionCount, Is.EqualTo(20));
            Assert.That(byCountAndLongest.Value.Rows.All(r => zonePolygon.Covers(r.RowLineGeometry)), Is.True);
            Assert.That(byCountAndLongest.Value.Rows.SelectMany(r => r.Positions).All(zonePolygon.Covers), Is.True);
            Assert.That(byCountAndLongest.Value.Rows[0].RowName, Is.EqualTo("Bed 1"));

            Assert.That(byEdgeAndSpacing.IsSuccess, Is.True);
            Assert.That(byEdgeAndSpacing.Value.EffectiveBearingDegrees, Is.EqualTo(0.0).Within(1.0));
            Assert.That(byEdgeAndSpacing.Value.TotalRowCount, Is.GreaterThanOrEqualTo(5));
            Assert.That(byEdgeAndSpacing.Value.TotalPositionCount, Is.GreaterThan(0));

            Assert.That(byCustomBearingNone.IsSuccess, Is.True);
            Assert.That(byCustomBearingNone.Value.EffectiveBearingDegrees, Is.EqualTo(45.0).Within(1e-6));
            Assert.That(byCustomBearingNone.Value.TotalPositionCount, Is.EqualTo(0));

            Assert.That(invalidEdgeIndex.Error.Code, Is.EqualTo(PlantingRowValidationCodes.ReferenceEdgeIndexOutOfRange));
            Assert.That(insufficientArea.Error, Is.EqualTo(ZoneErrors.InsufficientAreaForAutoLayout));
            Assert.That(rowsBudgetExceeded.Error, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded));
            Assert.That(positionsBudgetExceeded.Error, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded));
        });
    }

    [Test]
    public async Task PreviewAndCommitAutoGenerateZoneLayout_HandlesSuccessAlreadyHasRowsAndConcurrency()
    {
        var ownerId = Guid.NewGuid();
        var (orchard, zone, existingRow) = CreateHierarchy(ownerId, 106.7000, 10.7700, 60.0, 40.0);

        var orchardRepo = new FakeMemberOrchardRepository { Orchards = { orchard } };
        var zoneRepo = new FakeZoneRepository { Zones = { zone } };
        var rowRepo = new FakePlantingRowRepository();
        var posRepo = new FakePlantPositionRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var timeProvider = new FakeTimeProvider(FixedNow);

        var previewHandler = new PreviewAutoGenerateZoneLayoutQueryHandler(orchardRepo, zoneRepo, rowRepo, currentUser);
        var commitHandler = CreateAutoGenerateHandler(orchardRepo, zoneRepo, rowRepo, posRepo, historyRepo, currentUser, timeProvider);

        var previewResult = await previewHandler.Handle(
            new PreviewAutoGenerateZoneLayoutQuery(orchard.Id, zone.Id, "LongestZoneEdge", null, null, "ByCount", 3, null, "ByCountPerRow", 4, null, 2.0, "Auto", null),
            CancellationToken.None);

        var staleCommit = await commitHandler.Handle(
            new AutoGenerateZoneLayoutCommand(orchard.Id, zone.Id, "LongestZoneEdge", null, null, "ByCount", 3, null, "ByCountPerRow", 4, null, 2.0, "Auto", OtherRowVersion),
            CancellationToken.None);

        var commitResult = await commitHandler.Handle(
            new AutoGenerateZoneLayoutCommand(orchard.Id, zone.Id, "LongestZoneEdge", null, null, "ByCount", 3, null, "ByCountPerRow", 4, null, 2.0, "Auto", ValidRowVersion),
            CancellationToken.None);

        var duplicateConflict = await previewHandler.Handle(
            new PreviewAutoGenerateZoneLayoutQuery(orchard.Id, zone.Id, "LongestZoneEdge", null, null, "ByCount", 3, null, "ByCountPerRow", 4, null, 2.0, "Auto", null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(previewResult.IsSuccess, Is.True);
            Assert.That(previewResult.Value.TotalRowCount, Is.EqualTo(3));
            Assert.That(previewResult.Value.TotalPositionCount, Is.EqualTo(12));
            Assert.That(previewResult.Value.ZoneRowVersion, Is.EqualTo(ValidRowVersion));

            Assert.That(staleCommit.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));

            Assert.That(commitResult.IsSuccess, Is.True);
            Assert.That(commitResult.Value.TotalRowCount, Is.EqualTo(3));
            Assert.That(commitResult.Value.TotalPositionCount, Is.EqualTo(12));
            Assert.That(rowRepo.PlantingRows, Has.Count.EqualTo(3));
            Assert.That(posRepo.Positions, Has.Count.EqualTo(12));
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(15)); // 3 rows + 12 positions

            Assert.That(duplicateConflict.Error, Is.EqualTo(ZoneErrors.AlreadyHasPlantingRows));
        });

        _ = existingRow;
    }

    // -------------------------------------------------------------------------
    // Group D — LayoutVersions CRUD, Serializer, CopyLayout, & CloseCropSeason Hook
    // -------------------------------------------------------------------------

    [Test]
    public void OrchardLayoutSnapshotSerializer_RoundTripsValidPayloadAndRejectsEmptyOrOversized()
    {
        var payload = new OrchardLayoutSnapshotPayload(
            GeoJsonPolygonParser.FromPolygon(CreateMetricRectWgs84(106.7, 10.77, 120.0, 80.0)),
            9600.0,
            []);

        var compressed = OrchardLayoutSnapshotSerializer.Compress(payload);
        var roundTripped = OrchardLayoutSnapshotSerializer.Decompress(compressed);

        var emptyResult = OrchardLayoutSnapshotSerializer.Decompress([]);

        byte[] oversizedGzip;
        using (var ms = new MemoryStream())
        {
            using (var gzip = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
            {
                var chunk = new byte[64 * 1024];
                var iterations = (OrchardLayoutSnapshotSerializer.MaxDecompressedPayloadBytes / chunk.Length) + 2;
                for (var i = 0; i < iterations; i++)
                {
                    gzip.Write(chunk);
                }
            }

            oversizedGzip = ms.ToArray();
        }

        var oversizedResult = OrchardLayoutSnapshotSerializer.Decompress(oversizedGzip);

        Assert.Multiple(() =>
        {
            Assert.That(roundTripped.IsSuccess, Is.True);
            Assert.That(roundTripped.Value.BoundaryAreaSquareMeters, Is.EqualTo(9600.0));
            Assert.That(emptyResult.Error, Is.EqualTo(ZoneErrors.MapReadLimitExceeded));
            Assert.That(oversizedResult.Error, Is.EqualTo(ZoneErrors.MapReadLimitExceeded));
        });
    }

    [Test]
    public async Task CreateGetUpdateDeleteOrchardLayoutVersion_CoversLifecycleCapsAndSystemVersionProtection()
    {
        var ownerId = Guid.NewGuid();
        var (orchard, zone, _) = CreateHierarchy(ownerId);
        var season = CreateValidCropSeason(zone, new DateOnly(2026, 1, 1));

        var orchardRepo = new FakeMemberOrchardRepository { Orchards = { orchard } };
        var versionRepo = new FakeOrchardLayoutVersionRepository();
        var orchardQueries = new FakeOrchardQueries();
        var seasonRepo = new FakeCropSeasonRepository { Seasons = { season } };
        var snapshotService = new FakeOrchardLayoutSnapshotService(versionRepo);
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var timeProvider = new FakeTimeProvider(FixedNow);

        var createHandler = new CreateOrchardLayoutVersionCommandHandler(
            orchardRepo,
            versionRepo,
            seasonRepo,
            snapshotService,
            historyRepo,
            currentUser,
            timeProvider);

        var created = await createHandler.Handle(
            new CreateOrchardLayoutVersionCommand(orchard.Id, "Manual V1", "Initial snapshot", season.Id),
            CancellationToken.None);

        var foreignSeasonMissing = await createHandler.Handle(
            new CreateOrchardLayoutVersionCommand(orchard.Id, "Bad Season", null, Guid.NewGuid()),
            CancellationToken.None);

        versionRepo.ManualVersionCountOverride = OrchardLayoutVersion.MaxManualVersionsPerOrchard;
        var capExceeded = await createHandler.Handle(
            new CreateOrchardLayoutVersionCommand(orchard.Id, "Over Limit", null, null),
            CancellationToken.None);
        versionRepo.ManualVersionCountOverride = null;

        orchardQueries.LayoutVersionsPagedResponse = new PaginatedList<OrchardLayoutVersionSummaryResponse>([created.Value], 1, 1, 10);
        var getListResult = await new GetOrchardLayoutVersionsQueryHandler(orchardRepo, orchardQueries, currentUser)
            .Handle(new GetOrchardLayoutVersionsQuery(orchard.Id, 1, 10, season.Id, OrchardLayoutVersion.SourceTypeManual), CancellationToken.None);

        var detailDto = new OrchardLayoutVersionDetailResponse(
            created.Value.Id,
            orchard.Id,
            1,
            created.Value.VersionName,
            created.Value.Notes,
            OrchardLayoutVersion.SourceTypeManual,
            season.Id,
            season.SeasonName,
            FixedNow,
            0,
            0,
            0,
            0,
            null,
            null,
            []);
        orchardQueries.LayoutVersionDetailResponse = Result.Success(detailDto);
        var getByIdResult = await new GetOrchardLayoutVersionByIdQueryHandler(orchardRepo, orchardQueries, currentUser)
            .Handle(new GetOrchardLayoutVersionByIdQuery(orchard.Id, created.Value.Id), CancellationToken.None);

        var updateResult = await new UpdateOrchardLayoutVersionCommandHandler(orchardRepo, versionRepo, historyRepo, currentUser, timeProvider)
            .Handle(new UpdateOrchardLayoutVersionCommand(orchard.Id, created.Value.Id, "Renamed V1", "Updated notes"), CancellationToken.None);

        var systemVersion = OrchardLayoutVersion.Create(
            orchard.Id,
            2,
            "Auto before relocate",
            null,
            OrchardLayoutVersion.SourceTypeAutoBeforeRelocate,
            null,
            null,
            FixedNow,
            ownerId,
            1,
            0,
            0,
            0,
            100.0,
            [1, 2, 3]);
        await versionRepo.AddAsync(systemVersion);

        var deleteHandler = new DeleteOrchardLayoutVersionCommandHandler(orchardRepo, versionRepo, historyRepo, currentUser, timeProvider);
        var deleteSystemResult = await deleteHandler.Handle(
            new DeleteOrchardLayoutVersionCommand(orchard.Id, systemVersion.Id),
            CancellationToken.None);

        var deleteManualResult = await deleteHandler.Handle(
            new DeleteOrchardLayoutVersionCommand(orchard.Id, created.Value.Id),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(created.IsSuccess, Is.True);
            Assert.That(created.Value.SourceType, Is.EqualTo(OrchardLayoutVersion.SourceTypeManual));
            Assert.That(created.Value.CropSeasonName, Is.EqualTo(season.SeasonName));
            Assert.That(foreignSeasonMissing.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
            Assert.That(capExceeded.Error, Is.EqualTo(OrchardLayoutVersionErrors.MaxManualVersionsExceeded));

            Assert.That(getListResult.IsSuccess, Is.True);
            Assert.That(getListResult.Value.Items, Has.Count.EqualTo(1));
            Assert.That(getByIdResult.IsSuccess, Is.True);
            Assert.That(getByIdResult.Value.Id, Is.EqualTo(created.Value.Id));

            Assert.That(updateResult.IsSuccess, Is.True);
            Assert.That(updateResult.Value.VersionName, Is.EqualTo("Renamed V1"));
            Assert.That(updateResult.Value.Notes, Is.EqualTo("Updated notes"));

            Assert.That(deleteSystemResult.Error, Is.EqualTo(OrchardLayoutVersionErrors.CannotDeleteSystemVersion));
            Assert.That(deleteManualResult.IsSuccess, Is.True);
            Assert.That(versionRepo.Versions.Select(v => v.Id), Is.EquivalentTo((Guid[])[systemVersion.Id]));
        });
    }

    [Test]
    public async Task CopyLayoutFromVersion_SupportsRelativeTranslationAndRejectsIncompatiblePolygon()
    {
        var ownerId = Guid.NewGuid();
        var (orchard, targetZone, _) = CreateHierarchy(ownerId, 105.8500, 21.0200, 100.0, 60.0);

        var sourceZonePolygon = CreateMetricRectWgs84(106.7000, 10.7700, 100.0, 60.0);
        var metersPerDegLon = OrchardSpatialTransformHelper.ComputeMetersPerDegreeLongitude(10.7700);
        var p1 = OrchardSpatialTransformHelper.ToWgs84Coordinate(-20.0, -5.0, 106.7000, 10.7700, metersPerDegLon);
        var p2 = OrchardSpatialTransformHelper.ToWgs84Coordinate(20.0, -5.0, 106.7000, 10.7700, metersPerDegLon);
        var rowLine = GeoJsonLineStringParser.FromLineString(OrchardSpatialTransformHelper.Wgs84Factory.CreateLineString([p1, p2]))!;

        var sourceZoneId = Guid.NewGuid();
        var snapshotPayload = new OrchardLayoutSnapshotPayload(
            null,
            null,
            [
                new VersionedZoneDetailResponse(
                    sourceZoneId,
                    "Original Zone",
                    GeoJsonPolygonParser.FromPolygon(sourceZonePolygon)!,
                    6000.0,
                    1,
                    2,
                    0,
                    [],
                    [
                        new VersionedRowDetailResponse(
                            Guid.NewGuid(),
                            "Copied Row 1",
                            rowLine,
                            40.0,
                            2,
                            0,
                            [
                                new VersionedPositionDetailResponse(Guid.NewGuid(), 1, new PositionCoordinates(p1.X, p1.Y), null, 0),
                                new VersionedPositionDetailResponse(Guid.NewGuid(), 2, new PositionCoordinates(p2.X, p2.Y), null, 0)
                            ])
                    ])
            ]);

        var version = OrchardLayoutVersion.Create(
            orchard.Id,
            1,
            "Snapshot",
            null,
            OrchardLayoutVersion.SourceTypeManual,
            null,
            null,
            FixedNow,
            ownerId,
            1,
            1,
            2,
            0,
            null,
            OrchardLayoutSnapshotSerializer.Compress(snapshotPayload));

        var smallZone = Zone.Create(orchard.Id, "Tiny Zone", CreateMetricRectWgs84(105.8510, 21.0200, 10.0, 10.0));
        SetRowVersion(smallZone);

        var orchardRepo = new FakeMemberOrchardRepository { Orchards = { orchard } };
        var zoneRepo = new FakeZoneRepository { Zones = { targetZone, smallZone } };
        var rowRepo = new FakePlantingRowRepository();
        var posRepo = new FakePlantPositionRepository();
        var versionRepo = new FakeOrchardLayoutVersionRepository { Versions = { version } };
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = CreateCopyLayoutHandler(
            orchardRepo,
            zoneRepo,
            rowRepo,
            posRepo,
            versionRepo,
            historyRepo,
            new FakeCurrentUser(ownerId),
            new FakeTimeProvider(FixedNow));

        var missingSourceZone = await handler.Handle(
            new CopyLayoutFromVersionCommand(orchard.Id, targetZone.Id, version.Id, Guid.NewGuid(), true, ValidRowVersion),
            CancellationToken.None);

        var incompatibleZone = await handler.Handle(
            new CopyLayoutFromVersionCommand(orchard.Id, smallZone.Id, version.Id, sourceZoneId, true, ValidRowVersion),
            CancellationToken.None);

        var successWithPositions = await handler.Handle(
            new CopyLayoutFromVersionCommand(orchard.Id, targetZone.Id, version.Id, sourceZoneId, true, ValidRowVersion),
            CancellationToken.None);

        var alreadyHasRows = await handler.Handle(
            new CopyLayoutFromVersionCommand(orchard.Id, targetZone.Id, version.Id, sourceZoneId, false, ValidRowVersion),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(missingSourceZone.Error.Code, Is.EqualTo(OrchardLayoutVersionErrors.SourceZoneNotFoundInVersionCode));
            Assert.That(incompatibleZone.Error, Is.EqualTo(ZoneErrors.VersionLayoutIncompatibleWithCurrentPolygon));

            Assert.That(successWithPositions.IsSuccess, Is.True);
            Assert.That(successWithPositions.Value.TotalRowCount, Is.EqualTo(1));
            Assert.That(successWithPositions.Value.TotalPositionCount, Is.EqualTo(2));
            Assert.That(rowRepo.PlantingRows, Has.Count.EqualTo(1));
            Assert.That(targetZone.ZonePolygon.Covers(rowRepo.PlantingRows[0].RowLineGeometry), Is.True);
            Assert.That(posRepo.Positions, Has.Count.EqualTo(2));
            Assert.That(posRepo.Positions.All(p => targetZone.ZonePolygon.Covers(p.Coordinates)), Is.True);

            Assert.That(alreadyHasRows.Error, Is.EqualTo(ZoneErrors.AlreadyHasPlantingRows));
        });
    }

    [Test]
    public async Task CloseCropSeason_CapturesSeasonClosedLayoutVersionAndValidatesRules()
    {
        var ownerId = Guid.NewGuid();
        var (orchard, zone, _) = CreateHierarchy(ownerId);
        var startDate = new DateOnly(2026, 3, 1);
        var endDate = new DateOnly(2026, 11, 30);
        var season = CreateValidCropSeason(zone, startDate);

        var seasonRepo = new FakeCropSeasonRepository { Seasons = { season } };
        var versionRepo = new FakeOrchardLayoutVersionRepository();
        var snapshotService = new FakeOrchardLayoutSnapshotService(versionRepo);
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var timeProvider = new FakeTimeProvider(FixedNow);
        var clientIp = new FakeClientIpProvider("127.0.0.1");

        var validator = new CloseCropSeasonCommandValidator();
        var validValidation = validator.TestValidate(new CloseCropSeasonCommand(season.Id, endDate, ValidRowVersion));
        var invalidValidation = validator.TestValidate(new CloseCropSeasonCommand(Guid.Empty, default, "bad"));

        var handler = new CloseCropSeasonCommandHandler(
            seasonRepo,
            snapshotService,
            historyRepo,
            currentUser,
            timeProvider,
            clientIp);

        seasonRepo.HasUnfinishedTasksForSeasonResult = true;
        var blockedByTasks = await handler.Handle(
            new CloseCropSeasonCommand(season.Id, endDate, ValidRowVersion),
            CancellationToken.None);

        seasonRepo.HasUnfinishedTasksForSeasonResult = false;
        var concurrencyConflict = await handler.Handle(
            new CloseCropSeasonCommand(season.Id, endDate, OtherRowVersion),
            CancellationToken.None);

        var success = await handler.Handle(
            new CloseCropSeasonCommand(season.Id, endDate, ValidRowVersion),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            validValidation.ShouldNotHaveAnyValidationErrors();
            invalidValidation.ShouldHaveValidationErrorFor(x => x.CropSeasonId).WithErrorCode(CropSeasonValidationCodes.IdRequired);
            invalidValidation.ShouldHaveValidationErrorFor(x => x.EndDate).WithErrorCode(CropSeasonValidationCodes.ReviewDateRequired);
            invalidValidation.ShouldHaveValidationErrorFor(x => x.RowVersion).WithErrorCode(CropSeasonValidationCodes.RowVersionInvalidFormat);

            Assert.That(blockedByTasks.Error, Is.EqualTo(CropSeasonErrors.UnfinishedTasksRemain));
            Assert.That(concurrencyConflict.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));

            Assert.That(success.IsSuccess, Is.True);
            Assert.That(season.Status, Is.EqualTo(CropSeasonStatus.Closed));
            Assert.That(season.EndDate, Is.EqualTo(endDate));
            Assert.That(versionRepo.Versions, Has.Count.EqualTo(1));
            Assert.That(versionRepo.Versions[0].Id, Is.EqualTo(success.Value));
            Assert.That(versionRepo.Versions[0].SourceType, Is.EqualTo(OrchardLayoutVersion.SourceTypeCropSeasonClosed));
            Assert.That(versionRepo.Versions[0].CropSeasonId, Is.EqualTo(season.Id));
            Assert.That(versionRepo.Versions[0].CropSeasonName, Is.EqualTo(season.SeasonName));
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(1));
        });
    }
}
