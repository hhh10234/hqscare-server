using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Application.Features.Orchards.Queries.GetPlantingRowById;
using HQSCare.Application.Features.Orchards.Queries.GetPlantingRows;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Errors;
using NUnit.Framework;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public class GetPlantingRowQueriesTests
{
    private static PlantingRowResponse CreateSampleRowDto(Guid id, Guid zoneId) =>
        new(
            id,
            zoneId,
            "Hàng 1",
            new GeoJsonLineString("LineString", [[105.72, 10.02], [105.74, 10.04]]),
            Convert.ToBase64String(new byte[8] { 1, 2, 3, 4, 5, 6, 7, 8 }));

    [Test]
    public void GetRowsValidator_WhenValid_ShouldPass()
    {
        var validator = new GetPlantingRowsQueryValidator();
        var query = new GetPlantingRowsQuery(Guid.NewGuid(), Guid.NewGuid(), 1, 10);

        var result = validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void GetRowsValidator_WhenOrchardIdEmpty_ShouldFailWithOrchardIdRequired()
    {
        var validator = new GetPlantingRowsQueryValidator();
        var query = new GetPlantingRowsQuery(Guid.Empty, Guid.NewGuid(), 1, 10);

        var result = validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(PlantingRowValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void GetRowsValidator_WhenZoneIdEmpty_ShouldFailWithZoneIdRequired()
    {
        var validator = new GetPlantingRowsQueryValidator();
        var query = new GetPlantingRowsQuery(Guid.NewGuid(), Guid.Empty, 1, 10);

        var result = validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.ZoneId)
            .WithErrorCode(PlantingRowValidationCodes.ZoneIdRequired);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void GetRowsValidator_WhenPageNumberOutOfRange_ShouldFail(int pageNumber)
    {
        var validator = new GetPlantingRowsQueryValidator();
        var query = new GetPlantingRowsQuery(Guid.NewGuid(), Guid.NewGuid(), pageNumber, 10);

        var result = validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [TestCase(0)]
    [TestCase(101)]
    public void GetRowsValidator_WhenPageSizeOutOfRange_ShouldFail(int pageSize)
    {
        var validator = new GetPlantingRowsQueryValidator();
        var query = new GetPlantingRowsQuery(Guid.NewGuid(), Guid.NewGuid(), 1, pageSize);

        var result = validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }

    [Test]
    public async Task GetRowsHandler_WhenOrchardDoesNotBelongToOwner_ShouldReturnNotFound()
    {
        var orchardQueries = new FakeOrchardQueries { OrchardBelongsToOwnerResult = false };
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new GetPlantingRowsQueryHandler(orchardQueries, currentUser);

        var query = new GetPlantingRowsQuery(Guid.NewGuid(), Guid.NewGuid(), 1, 10);
        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(query.OrchardId).Code));
        });
    }

    [Test]
    public async Task GetRowsHandler_WhenZoneDoesNotBelongToOrchard_ShouldReturnNotFound()
    {
        var orchardQueries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            ZoneBelongsToOrchardResult = false
        };
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new GetPlantingRowsQueryHandler(orchardQueries, currentUser);

        var query = new GetPlantingRowsQuery(Guid.NewGuid(), Guid.NewGuid(), 1, 10);
        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.NotFound(query.ZoneId).Code));
        });
    }

    [Test]
    public async Task GetRowsHandler_WhenValid_ShouldReturnPagedList()
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var sampleRow = CreateSampleRowDto(Guid.NewGuid(), zoneId);
        var pagedList = new PaginatedList<PlantingRowResponse>([sampleRow], 1, 1, 10);

        var orchardQueries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            ZoneBelongsToOrchardResult = true,
            PlantingRowsPagedResponse = pagedList
        };
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new GetPlantingRowsQueryHandler(orchardQueries, currentUser);

        var query = new GetPlantingRowsQuery(orchardId, zoneId, 1, 10);
        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Items, Has.Count.EqualTo(1));
            Assert.That(result.Value.Metadata.TotalCount, Is.EqualTo(1));
        });
    }

    [Test]
    public void GetRowByIdValidator_WhenValid_ShouldPass()
    {
        var validator = new GetPlantingRowByIdQueryValidator();
        var query = new GetPlantingRowByIdQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var result = validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void GetRowByIdValidator_WhenRowIdEmpty_ShouldFailWithRowIdRequired()
    {
        var validator = new GetPlantingRowByIdQueryValidator();
        var query = new GetPlantingRowByIdQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty);

        var result = validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.RowId)
            .WithErrorCode(PlantingRowValidationCodes.RowIdRequired);
    }

    [Test]
    public async Task GetRowByIdHandler_WhenRowNotFound_ShouldReturnNotFound()
    {
        var orchardQueries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            ZoneBelongsToOrchardResult = true,
            PlantingRowResponse = null
        };
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new GetPlantingRowByIdQueryHandler(orchardQueries, currentUser);

        var query = new GetPlantingRowByIdQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantingRowErrors.NotFound(query.RowId).Code));
        });
    }

    [Test]
    public async Task GetRowByIdHandler_WhenValid_ShouldReturnRowDto()
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var sampleRow = CreateSampleRowDto(rowId, zoneId);

        var orchardQueries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            ZoneBelongsToOrchardResult = true,
            PlantingRowResponse = sampleRow
        };
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new GetPlantingRowByIdQueryHandler(orchardQueries, currentUser);

        var query = new GetPlantingRowByIdQuery(orchardId, zoneId, rowId);
        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Id, Is.EqualTo(rowId));
            Assert.That(result.Value.RowName, Is.EqualTo(sampleRow.RowName));
        });
    }
}
