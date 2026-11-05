using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Application.Features.Orchards.Queries.GetAllZones;
using HQSCare.Application.Features.Orchards.Queries.GetZoneById;
using HQSCare.Application.Features.Orchards.Queries.GetZonesPaged;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public class GetZoneQueriesTests
{
    [Test]
    public async Task GetZoneById_WhenOrchardDoesNotBelongToOwner_ShouldReturnNotFound()
    {
        var queries = new FakeOrchardQueries { OrchardBelongsToOwnerResult = false };
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new GetZoneByIdQueryHandler(queries, currentUser);

        var orchardId = Guid.NewGuid();
        var result = await handler.Handle(new GetZoneByIdQuery(orchardId, Guid.NewGuid()), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(orchardId).Code));
        });
    }

    [Test]
    public async Task GetZoneById_WhenZoneNotFound_ShouldReturnNotFound()
    {
        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            ZoneResponse = null
        };
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new GetZoneByIdQueryHandler(queries, currentUser);

        var zoneId = Guid.NewGuid();
        var result = await handler.Handle(new GetZoneByIdQuery(Guid.NewGuid(), zoneId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.NotFound(zoneId).Code));
        });
    }

    [Test]
    public async Task GetZonesPaged_WhenOrchardDoesNotBelongToOwner_ShouldReturnNotFound()
    {
        var queries = new FakeOrchardQueries { OrchardBelongsToOwnerResult = false };
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new GetZonesPagedQueryHandler(queries, currentUser);

        var orchardId = Guid.NewGuid();
        var result = await handler.Handle(new GetZonesPagedQuery(orchardId, 1, 10), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(orchardId).Code));
        });
    }

    [Test]
    public async Task GetZonesPaged_WhenValid_ShouldReturnPaginatedList()
    {
        var orchardId = Guid.NewGuid();
        var zoneDto = new ZoneDto(
            Guid.NewGuid(),
            orchardId,
            "ZN-01",
            "Khu 1",
            new GeoJsonPolygonDto("Polygon", []),
            "token");

        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            ZonesPagedResponse = new PaginatedList<ZoneDto>([zoneDto], 1, 1, 10)
        };
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new GetZonesPagedQueryHandler(queries, currentUser);

        var result = await handler.Handle(new GetZonesPagedQuery(orchardId, 1, 10), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Metadata.TotalCount, Is.EqualTo(1));
            Assert.That(result.Value.Items.Count, Is.EqualTo(1));
            Assert.That(result.Value.Items[0].ZoneCode, Is.EqualTo("ZN-01"));
        });
    }

    [Test]
    public void GetAllZonesValidator_WhenOrchardIdEmpty_ShouldFailWithOrchardIdRequired()
    {
        var validator = new GetAllZonesQueryValidator();
        var result = validator.TestValidate(new GetAllZonesQuery(Guid.Empty));

        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(ZoneValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void GetAllZonesValidator_WhenOrchardIdValid_ShouldPassValidation()
    {
        var validator = new GetAllZonesQueryValidator();
        var result = validator.TestValidate(new GetAllZonesQuery(Guid.NewGuid()));

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public async Task GetAllZones_WhenOrchardDoesNotBelongToOwner_ShouldReturnNotFound()
    {
        var queries = new FakeOrchardQueries { OrchardBelongsToOwnerResult = false };
        var budgetGuard = new FakeZoneMapPayloadBudgetGuard();
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new GetAllZonesQueryHandler(queries, budgetGuard, currentUser);

        var orchardId = Guid.NewGuid();
        var result = await handler.Handle(new GetAllZonesQuery(orchardId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(orchardId).Code));
            Assert.That(budgetGuard.CallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetAllZones_WhenQueriesReturnsMapReadLimitExceeded_ShouldPropagateFailureWithoutCallingBudgetGuard()
    {
        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            AllZonesResponse = Result.Failure<ZoneMapListDto>(ZoneErrors.MapReadLimitExceeded)
        };
        var budgetGuard = new FakeZoneMapPayloadBudgetGuard();
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new GetAllZonesQueryHandler(queries, budgetGuard, currentUser);

        var result = await handler.Handle(new GetAllZonesQuery(Guid.NewGuid()), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.MapReadLimitExceeded.Code));
            Assert.That(budgetGuard.CallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetAllZones_WhenByteBudgetGuardReportsExceeded_ShouldReturnMapReadLimitExceeded()
    {
        var orchardId = Guid.NewGuid();
        var zoneDto = new ZoneDto(
            Guid.NewGuid(),
            orchardId,
            "ZN-01",
            "Khu 1",
            new GeoJsonPolygonDto("Polygon", []),
            "token");

        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            AllZonesResponse = Result.Success(new ZoneMapListDto([zoneDto]))
        };
        var budgetGuard = new FakeZoneMapPayloadBudgetGuard
        {
            BudgetResult = Result.Failure(ZoneErrors.MapReadLimitExceeded)
        };
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new GetAllZonesQueryHandler(queries, budgetGuard, currentUser);

        var result = await handler.Handle(new GetAllZonesQuery(orchardId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.MapReadLimitExceeded.Code));
            Assert.That(budgetGuard.CallCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetAllZones_WhenWithinAllBudgets_ShouldReturnZoneMapListDto()
    {
        var orchardId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var zoneDto = new ZoneDto(
            Guid.NewGuid(),
            orchardId,
            "ZN-01",
            "Khu 1",
            new GeoJsonPolygonDto("Polygon", []),
            "token");

        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            AllZonesResponse = Result.Success(new ZoneMapListDto([zoneDto]))
        };
        var budgetGuard = new FakeZoneMapPayloadBudgetGuard { BudgetResult = Result.Success() };
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new GetAllZonesQueryHandler(queries, budgetGuard, currentUser);

        var result = await handler.Handle(new GetAllZonesQuery(orchardId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Items, Has.Count.EqualTo(1));
            Assert.That(result.Value.Items[0].ZoneCode, Is.EqualTo("ZN-01"));
            Assert.That(queries.LastRequestedOrchardId, Is.EqualTo(orchardId));
            Assert.That(queries.LastRequestedOwnerId, Is.EqualTo(ownerId));
            Assert.That(budgetGuard.CallCount, Is.EqualTo(1));
        });
    }
}
