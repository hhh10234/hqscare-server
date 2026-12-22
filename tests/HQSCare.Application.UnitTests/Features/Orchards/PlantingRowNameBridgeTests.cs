using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Commands.CreatePlantingRowByName;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Application.Features.Orchards.Queries.GetPlantingRowNameOptions;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public sealed class PlantingRowNameBridgeTests
{
    private static GeoJsonLineString InsideLine => new("LineString", [[105.72, 10.02], [105.74, 10.04]]);

    [Test]
    public async Task Create_WhenOwned_WritesInternalCodeAndAuditAndReturnsDeferredVersion()
    {
        var fixture = new CreateFixture();
        var command = new CreatePlantingRowByNameCommand(fixture.OrchardId, fixture.ZoneId, "  North Row  ", InsideLine);

        var result = await fixture.Handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var row = fixture.Rows.PlantingRows.Single();
        var history = fixture.History.Histories.Single();
        byte[] version = [0, 1, 2, 3, 4, 5, 6, 7];
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.RowVersion))!.SetValue(row, version);
        Assert.Multiple(() =>
        {
#if NAME_KEY_DROP
            Assert.That(fixture.Rows.LegacyCodes, Is.Empty);
            Assert.That(history.NewValues, Does.Not.Contain("RowCode"));
#else
            Assert.That(fixture.Rows.GetTrackedCode(row), Does.Match("^ROW_[0-9A-F]{32}$"));
            Assert.That(history.NewValues, Does.Contain(fixture.Rows.GetTrackedCode(row)));
#endif
            Assert.That(row.ZoneId, Is.EqualTo(fixture.ZoneId));
            Assert.That(result.Value.Id, Is.EqualTo(row.Id));
            Assert.That(result.Value.RowName, Is.EqualTo("North Row"));
            Assert.That(result.Value.RowLineGeometry, Is.EqualTo(command.RowLineGeometry));
            Assert.That(result.Value.RowVersion, Is.EqualTo(Convert.ToBase64String(version)));
            Assert.That(history.ChangedBy, Is.EqualTo(fixture.OwnerId));
            Assert.That(history.EntityId, Is.EqualTo(row.Id));
        });
    }

    [TestCase("orchard")]
    [TestCase("zone")]
    [TestCase("geometry")]
    public async Task Create_WhenInvalid_DoesNotWriteRowOrHistory(string rejectedTarget)
    {
        var fixture = new CreateFixture();
        var orchardId = rejectedTarget == "orchard" ? Guid.NewGuid() : fixture.OrchardId;
        var zoneId = rejectedTarget == "zone" ? Guid.NewGuid() : fixture.ZoneId;
        var line = rejectedTarget == "geometry" ? new GeoJsonLineString("LineString", [[105.72, 10.02], [105.85, 10.04]]) : InsideLine;
        var expected = rejectedTarget switch
        {
            "orchard" => MemberOrchardErrors.NotFound(orchardId).Code,
            "zone" => ZoneErrors.NotFound(zoneId).Code,
            _ => PlantingRowErrors.NotWithinZonePolygon.Code
        };

        var result = await fixture.Handler.Handle(new CreatePlantingRowByNameCommand(orchardId, zoneId, "North Row", line), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(expected));
            Assert.That(fixture.Rows.PlantingRows, Is.Empty);
            Assert.That(fixture.History.Histories, Is.Empty);
        });
    }

    [Test]
    public void ValidateCreate_WhenFieldsInvalid_UsesExistingFieldCodes()
    {
        var validator = new CreatePlantingRowByNameCommandValidator();
        var missing = validator.TestValidate(new CreatePlantingRowByNameCommand(Guid.Empty, Guid.Empty, "  ", null!));
        missing.ShouldHaveValidationErrorFor(x => x.OrchardId).WithErrorCode(PlantingRowValidationCodes.OrchardIdRequired);
        missing.ShouldHaveValidationErrorFor(x => x.ZoneId).WithErrorCode(PlantingRowValidationCodes.ZoneIdRequired);
        missing.ShouldHaveValidationErrorFor(x => x.RowName).WithErrorCode(PlantingRowValidationCodes.RowNameRequired);
        missing.ShouldHaveValidationErrorFor(x => x.RowLineGeometry).WithErrorCode(PlantingRowValidationCodes.RowLineGeometryRequired);

        var invalid = validator.TestValidate(new CreatePlantingRowByNameCommand(
            Guid.NewGuid(), Guid.NewGuid(), new string('a', 101), new GeoJsonLineString("Point", [])));
        invalid.ShouldHaveValidationErrorFor(x => x.RowName).WithErrorCode(PlantingRowValidationCodes.RowNameTooLong);
        invalid.ShouldHaveValidationErrorFor(x => x.RowLineGeometry).WithErrorCode(PlantingRowValidationCodes.RowLineGeometryInvalidFormat);
        validator.TestValidate(new CreatePlantingRowByNameCommand(Guid.NewGuid(), Guid.NewGuid(), "North Row", InsideLine))
            .ShouldNotHaveAnyValidationErrors();
    }

    [TestCase("  North  ", "North")]
    [TestCase("  ", null)]
    public async Task Read_WhenOwned_ForwardsScopeAndReturnsOptions(string searchTerm, string? expectedTerm)
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var actor = new FakeCurrentUser(Guid.NewGuid());
        var option = new PlantingRowNameOptionResponse(Guid.NewGuid(), zoneId, "North Row", InsideLine) { RowVersion = "token" };
        var queries = new FakeOrchardQueries { PlantingRowNameOptionsResponse = new PaginatedList<PlantingRowNameOptionResponse>([option], 11, 2, 10) };
        var handler = new GetPlantingRowNameOptionsQueryHandler(queries, actor);
        using var cancellation = new CancellationTokenSource();

        var result = await handler.Handle(new GetPlantingRowNameOptionsQuery(orchardId, zoneId, searchTerm, 2, 10), cancellation.Token);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(queries.LastOwnershipCheckOwnerId, Is.EqualTo(actor.Id));
            Assert.That(queries.LastPlantingRowNameOptionsRequest, Is.EqualTo((orchardId, zoneId, actor.Id, expectedTerm, 2, 10, cancellation.Token)));
            Assert.That(result.Value.Items, Is.EqualTo(new[] { option }));
        });
    }

    [TestCase(false, 0)]
    [TestCase(true, 1)]
    public async Task Read_WhenScopeUnavailable_ReturnsNotFoundBeforeReadingOptions(bool owned, int zoneChecks)
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var queries = new FakeOrchardQueries { OrchardBelongsToOwnerResult = owned, ZoneBelongsToOrchardResult = false };
        var handler = new GetPlantingRowNameOptionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));

        var result = await handler.Handle(new GetPlantingRowNameOptionsQuery(orchardId, zoneId, null, 1, 10), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(owned ? ZoneErrors.NotFound(zoneId).Code : MemberOrchardErrors.NotFound(orchardId).Code));
            Assert.That(queries.ZoneCheckCount, Is.EqualTo(zoneChecks));
            Assert.That(queries.LastPlantingRowNameOptionsRequest, Is.Null);
        });
    }

    [Test]
    public void ValidateRead_WhenFieldsInvalid_UsesExistingFieldCodes()
    {
        var result = new GetPlantingRowNameOptionsQueryValidator().TestValidate(
            new GetPlantingRowNameOptionsQuery(Guid.Empty, Guid.Empty, new string('a', 101), int.MaxValue, 101));
        result.ShouldHaveValidationErrorFor(x => x.OrchardId).WithErrorCode(PlantingRowValidationCodes.OrchardIdRequired);
        result.ShouldHaveValidationErrorFor(x => x.ZoneId).WithErrorCode(PlantingRowValidationCodes.ZoneIdRequired);
        result.ShouldHaveValidationErrorFor(x => x.SearchTerm).WithErrorCode(CommonValidationCodes.SearchTermTooLong);
        result.ShouldHaveValidationErrorFor(x => x.PageNumber).WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
        result.ShouldHaveValidationErrorFor(x => x.PageSize).WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }

    private sealed class CreateFixture
    {
        public Guid OwnerId { get; } = Guid.NewGuid();
        public Guid OrchardId { get; }
        public Guid ZoneId { get; }
        public FakePlantingRowRepository Rows { get; } = new();
        public FakeChangeHistoryRepository History { get; } = new();
        public CreatePlantingRowByNameCommandHandler Handler { get; }

        public CreateFixture()
        {
            var orchard = MemberOrchard.Create("Test Orchard", "Test Address");
            orchard.AssignOwner(OwnerId);
            var orchardRepository = new FakeMemberOrchardRepository();
            orchardRepository.Orchards.Add(orchard);
            OrchardId = orchard.Id;

            var geometryFactory = new GeometryFactory(new PrecisionModel(), 4326);
            var polygon = geometryFactory.CreatePolygon([
                new Coordinate(105.70, 10.00), new Coordinate(105.80, 10.00), new Coordinate(105.80, 10.10),
                new Coordinate(105.70, 10.10), new Coordinate(105.70, 10.00)
            ]);
            var zone = Zone.Create(orchard.Id, "Test Zone", polygon);
            var zoneRepository = new FakeZoneRepository();
            zoneRepository.Zones.Add(zone);
            ZoneId = zone.Id;
            Handler = new CreatePlantingRowByNameCommandHandler(orchardRepository, zoneRepository, Rows, History, new FakeCurrentUser(OwnerId), TimeProvider.System);
        }
    }
}
