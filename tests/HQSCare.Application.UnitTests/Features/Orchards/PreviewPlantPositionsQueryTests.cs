using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Queries.PreviewPlantPositions;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public class PreviewPlantPositionsQueryTests
{
    private static readonly GeometryFactory Factory = new(new PrecisionModel(), 4326);

    private static Polygon CreateStandardZonePolygon()
    {
        return Factory.CreatePolygon(
        [
            new Coordinate(105.0, 10.0),
            new Coordinate(106.0, 10.0),
            new Coordinate(106.0, 11.0),
            new Coordinate(105.0, 11.0),
            new Coordinate(105.0, 10.0)
        ]);
    }

    private static LineString CreateStandardRowLine()
    {
        return Factory.CreateLineString(
        [
            new Coordinate(105.2, 10.2),
            new Coordinate(105.8, 10.8)
        ]);
    }

    [Test]
    public void Validator_WhenValidQuery_ShouldPass()
    {
        var validator = new PreviewPlantPositionsQueryValidator();
        var query = new PreviewPlantPositionsQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Generate", 10);
        var result = validator.TestValidate(query);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validator_WhenOrchardIdEmpty_ShouldFail()
    {
        var validator = new PreviewPlantPositionsQueryValidator();
        var query = new PreviewPlantPositionsQuery(Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), "Generate", 10);
        var result = validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(PlantPositionValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void Validator_WhenZoneIdEmpty_ShouldFail()
    {
        var validator = new PreviewPlantPositionsQueryValidator();
        var query = new PreviewPlantPositionsQuery(Guid.NewGuid(), Guid.Empty, Guid.NewGuid(), "Generate", 10);
        var result = validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.ZoneId)
            .WithErrorCode(PlantPositionValidationCodes.ZoneIdRequired);
    }

    [Test]
    public void Validator_WhenRowIdEmpty_ShouldFail()
    {
        var validator = new PreviewPlantPositionsQueryValidator();
        var query = new PreviewPlantPositionsQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, "Generate", 10);
        var result = validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.RowId)
            .WithErrorCode(PlantPositionValidationCodes.RowIdRequired);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("UnknownMode")]
    public void Validator_WhenModeInvalid_ShouldFail(string? mode)
    {
        var validator = new PreviewPlantPositionsQueryValidator();
        var query = new PreviewPlantPositionsQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), mode!, 10);
        var result = validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.Mode)
            .WithErrorCode(PlantPositionValidationCodes.ModeInvalid);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Validator_WhenCountNotPositive_ShouldFail(int count)
    {
        var validator = new PreviewPlantPositionsQueryValidator();
        var query = new PreviewPlantPositionsQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Generate", count);
        var result = validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.Count)
            .WithErrorCode(PlantPositionValidationCodes.CountPositiveRequired);
    }

    [Test]
    public void Validator_WhenCountExceeds500_ShouldFail()
    {
        var validator = new PreviewPlantPositionsQueryValidator();
        var query = new PreviewPlantPositionsQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Generate", 501);
        var result = validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.Count)
            .WithErrorCode(PlantPositionValidationCodes.CountOutOfRange);
    }

    [Test]
    public async Task Handler_WhenSnapshotFails_ShouldReturnFailure()
    {
        var queries = new FakePlantPositionQueries
        {
            PreviewSnapshotResult = Result.Failure<RowPreviewSnapshot>(MemberOrchardErrors.NotFound(Guid.NewGuid()))
        };
        var handler = new PreviewPlantPositionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));
        var query = new PreviewPlantPositionsQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Generate", 10);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
    }

    [Test]
    public async Task Handler_WhenOrchardInactive_ShouldReturnOrchardInactive()
    {
        var snapshot = new RowPreviewSnapshot(
            Guid.NewGuid(),
            false,
            Guid.NewGuid(),
            CreateStandardZonePolygon(),
            [1, 2, 3, 4, 5, 6, 7, 8],
            Guid.NewGuid(),
            CreateStandardRowLine(),
            [1, 2, 3, 4, 5, 6, 7, 8],
            [],
            false,
            false);

        var queries = new FakePlantPositionQueries
        {
            PreviewSnapshotResult = Result.Success(snapshot)
        };
        var handler = new PreviewPlantPositionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));
        var query = new PreviewPlantPositionsQuery(snapshot.OrchardId, snapshot.ZoneId, snapshot.RowId, "Generate", 10);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.OrchardInactive));
    }

    [Test]
    public async Task Handler_WhenLineStringVerticesExceed200_ShouldReturnBudgetExceeded()
    {
        var coordinates = new List<Coordinate>();
        for (var i = 0; i < 205; i++)
        {
            coordinates.Add(new Coordinate(105.1 + i * 0.001, 10.1 + i * 0.001));
        }

        var complexLine = Factory.CreateLineString([.. coordinates]);

        var snapshot = new RowPreviewSnapshot(
            Guid.NewGuid(),
            true,
            Guid.NewGuid(),
            CreateStandardZonePolygon(),
            [1, 2, 3, 4, 5, 6, 7, 8],
            Guid.NewGuid(),
            complexLine,
            [1, 2, 3, 4, 5, 6, 7, 8],
            [],
            false,
            false);

        var queries = new FakePlantPositionQueries
        {
            PreviewSnapshotResult = Result.Success(snapshot)
        };
        var handler = new PreviewPlantPositionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));
        var query = new PreviewPlantPositionsQuery(snapshot.OrchardId, snapshot.ZoneId, snapshot.RowId, "Generate", 10);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded));
    }

    [Test]
    public async Task Handler_WhenGenerateModeAndRowHasPlants_ShouldReturnCannotRegenerateWithPlants()
    {
        var snapshot = new RowPreviewSnapshot(
            Guid.NewGuid(),
            true,
            Guid.NewGuid(),
            CreateStandardZonePolygon(),
            [1, 2, 3, 4, 5, 6, 7, 8],
            Guid.NewGuid(),
            CreateStandardRowLine(),
            [1, 2, 3, 4, 5, 6, 7, 8],
            [],
            true,
            false);

        var queries = new FakePlantPositionQueries
        {
            PreviewSnapshotResult = Result.Success(snapshot)
        };
        var handler = new PreviewPlantPositionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));
        var query = new PreviewPlantPositionsQuery(snapshot.OrchardId, snapshot.ZoneId, snapshot.RowId, "Generate", 10);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(PlantPositionErrors.CannotRegenerateWithPlants));
    }

    [Test]
    public async Task Handler_WhenAppendModeWithPlants_ShouldSucceed()
    {
        var existing = new List<DetachedPlantPosition>
        {
            new(Guid.NewGuid(), 1, Factory.CreatePoint(new Coordinate(105.2, 10.2)), [1, 2, 3, 4, 5, 6, 7, 8], true)
        };

        var snapshot = new RowPreviewSnapshot(
            Guid.NewGuid(),
            true,
            Guid.NewGuid(),
            CreateStandardZonePolygon(),
            [1, 2, 3, 4, 5, 6, 7, 8],
            Guid.NewGuid(),
            CreateStandardRowLine(),
            [1, 2, 3, 4, 5, 6, 7, 8],
            existing,
            true,
            true);

        var queries = new FakePlantPositionQueries
        {
            PreviewSnapshotResult = Result.Success(snapshot)
        };
        var handler = new PreviewPlantPositionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));
        var query = new PreviewPlantPositionsQuery(snapshot.OrchardId, snapshot.ZoneId, snapshot.RowId, "Append", 3);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Positions, Has.Count.EqualTo(4));
        Assert.That(result.Value.Positions[0].PositionCode, Is.EqualTo(1));
        Assert.That(result.Value.Positions[0].ExpectedAction, Is.EqualTo("Unchanged"));
        Assert.That(result.Value.Positions[1].PositionCode, Is.EqualTo(2));
        Assert.That(result.Value.Positions[1].ExpectedAction, Is.EqualTo("Create"));
        Assert.That(result.Value.Positions[2].PositionCode, Is.EqualTo(3));
        Assert.That(result.Value.Positions[2].ExpectedAction, Is.EqualTo("Create"));
        Assert.That(result.Value.Positions[3].PositionCode, Is.EqualTo(4));
        Assert.That(result.Value.Positions[3].ExpectedAction, Is.EqualTo("Create"));
        Assert.That(result.Value.LayoutSnapshotToken, Has.Length.EqualTo(43));
    }

    [Test]
    public async Task Handler_WhenGenerateInitial_ShouldReturnEndpointsAndMidpoint()
    {
        var snapshot = new RowPreviewSnapshot(
            Guid.NewGuid(),
            true,
            Guid.NewGuid(),
            CreateStandardZonePolygon(),
            [1, 2, 3, 4, 5, 6, 7, 8],
            Guid.NewGuid(),
            CreateStandardRowLine(),
            [1, 2, 3, 4, 5, 6, 7, 8],
            [],
            false,
            false);

        var queries = new FakePlantPositionQueries
        {
            PreviewSnapshotResult = Result.Success(snapshot)
        };
        var handler = new PreviewPlantPositionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));
        var query = new PreviewPlantPositionsQuery(snapshot.OrchardId, snapshot.ZoneId, snapshot.RowId, "Generate", 3);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Positions, Has.Count.EqualTo(3));
        Assert.That(result.Value.Positions[0].Coordinates.Longitude, Is.EqualTo(105.2));
        Assert.That(result.Value.Positions[0].Coordinates.Latitude, Is.EqualTo(10.2));
        Assert.That(result.Value.Positions[2].Coordinates.Longitude, Is.EqualTo(105.8));
        Assert.That(result.Value.Positions[2].Coordinates.Latitude, Is.EqualTo(10.8));
        Assert.That(result.Value.Positions[0].PositionCode, Is.EqualTo(1));
        Assert.That(result.Value.Positions[1].PositionCode, Is.EqualTo(2));
        Assert.That(result.Value.Positions[2].PositionCode, Is.EqualTo(3));
        Assert.That(result.Value.LayoutSnapshotToken, Has.Length.EqualTo(43));
    }

    [Test]
    public async Task Handler_WhenGenerateCountLessThanExisting_ReturnsSurplusPositionIds()
    {
        var surplusId = Guid.NewGuid();
        var existing = new List<DetachedPlantPosition>
        {
            new(Guid.NewGuid(), 1, Factory.CreatePoint(new Coordinate(105.2, 10.2)), [1, 2, 3, 4, 5, 6, 7, 8], false),
            new(Guid.NewGuid(), 2, Factory.CreatePoint(new Coordinate(105.5, 10.5)), [1, 2, 3, 4, 5, 6, 7, 8], false),
            new(surplusId, 3, Factory.CreatePoint(new Coordinate(105.8, 10.8)), [1, 2, 3, 4, 5, 6, 7, 8], false)
        };

        var snapshot = new RowPreviewSnapshot(
            Guid.NewGuid(),
            true,
            Guid.NewGuid(),
            CreateStandardZonePolygon(),
            [1, 2, 3, 4, 5, 6, 7, 8],
            Guid.NewGuid(),
            CreateStandardRowLine(),
            [1, 2, 3, 4, 5, 6, 7, 8],
            existing,
            false,
            false);

        var queries = new FakePlantPositionQueries
        {
            PreviewSnapshotResult = Result.Success(snapshot)
        };
        var handler = new PreviewPlantPositionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));
        var query = new PreviewPlantPositionsQuery(snapshot.OrchardId, snapshot.ZoneId, snapshot.RowId, "Generate", 2);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Positions, Has.Count.EqualTo(2));
            Assert.That(result.Value.SurplusCount, Is.EqualTo(1));
            Assert.That(result.Value.SurplusPositionIds, Is.EqualTo((Guid[])[surplusId]));
            Assert.That(result.Value.CannotReduceDueToHistory, Is.False);
        });
    }

    [Test]
    public async Task Handler_WhenRowHasPlantsAndGenerateMode_ReturnsCannotRegenerateWithPlants()
    {
        var existing = new List<DetachedPlantPosition>
        {
            new(Guid.NewGuid(), 1, Factory.CreatePoint(new Coordinate(105.2, 10.2)), [1, 2, 3, 4, 5, 6, 7, 8], false)
        };

        var snapshot = new RowPreviewSnapshot(
            Guid.NewGuid(),
            true,
            Guid.NewGuid(),
            CreateStandardZonePolygon(),
            [1, 2, 3, 4, 5, 6, 7, 8],
            Guid.NewGuid(),
            CreateStandardRowLine(),
            [1, 2, 3, 4, 5, 6, 7, 8],
            existing,
            true,
            true); // hasPlantsOnRow = true

        var queries = new FakePlantPositionQueries
        {
            PreviewSnapshotResult = Result.Success(snapshot)
        };
        var handler = new PreviewPlantPositionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));
        var query = new PreviewPlantPositionsQuery(snapshot.OrchardId, snapshot.ZoneId, snapshot.RowId, "Generate", 3);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(PlantPositionErrors.CannotRegenerateWithPlants.Code));
    }

    [Test]
    public void Handler_WhenCancellationRequested_ThrowsOperationCanceledException()
    {
        var snapshot = new RowPreviewSnapshot(
            Guid.NewGuid(),
            true,
            Guid.NewGuid(),
            CreateStandardZonePolygon(),
            [1, 2, 3, 4, 5, 6, 7, 8],
            Guid.NewGuid(),
            CreateStandardRowLine(),
            [1, 2, 3, 4, 5, 6, 7, 8],
            [],
            false,
            false);

        var queries = new FakePlantPositionQueries
        {
            PreviewSnapshotResult = Result.Success(snapshot)
        };
        var handler = new PreviewPlantPositionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));
        var query = new PreviewPlantPositionsQuery(snapshot.OrchardId, snapshot.ZoneId, snapshot.RowId, "Generate", 3);

        var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await handler.Handle(query, cts.Token));
    }
}
