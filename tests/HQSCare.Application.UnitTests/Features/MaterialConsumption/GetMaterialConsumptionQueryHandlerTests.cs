using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MaterialConsumption;
using HQSCare.Application.Features.MaterialConsumption.Contracts;
using HQSCare.Application.Features.MaterialConsumption.Queries.GetMaterialConsumption;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.MaterialConsumption;

[TestFixture]
public class GetMaterialConsumptionQueryHandlerTests
{
    private Guid _ownerId;
    private Guid _orchardId;
    private FakeOrchardQueries _orchardQueries = null!;
    private FakeConsumptionQueries _consumptionQueries = null!;
    private GetMaterialConsumptionQueryHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _orchardId = Guid.NewGuid();
        _orchardQueries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            ZoneBelongsToOrchardResult = true
        };
        _consumptionQueries = new FakeConsumptionQueries();
        _handler = new GetMaterialConsumptionQueryHandler(_orchardQueries, _consumptionQueries, new FakeCurrentUser(_ownerId));
    }

    [Test]
    public async Task Handle_OrchardNotOwned_ReturnsMemberOrchardNotFoundWithoutFurtherChecks()
    {
        _orchardQueries.OrchardBelongsToOwnerResult = false;
        var query = new GetMaterialConsumptionQuery(_orchardId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(_consumptionQueries.CropSeasonCheckCount, Is.Zero);
            Assert.That(_orchardQueries.ZoneCheckCount, Is.Zero);
            Assert.That(_consumptionQueries.ItemCheckCount, Is.Zero);
            Assert.That(_consumptionQueries.GetCallCount, Is.Zero);
        });
    }

    [Test]
    public async Task Handle_ChecksOwnershipWithCurrentUserId()
    {
        await _handler.Handle(new GetMaterialConsumptionQuery(_orchardId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(_orchardQueries.LastOwnershipCheckOwnerId, Is.EqualTo(_ownerId));
            Assert.That(_orchardQueries.OwnershipCheckCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Handle_CropSeasonNotInOrchard_ReturnsCropSeasonNotFound()
    {
        _consumptionQueries.CropSeasonBelongsResult = false;
        var query = new GetMaterialConsumptionQuery(_orchardId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(_orchardQueries.ZoneCheckCount, Is.Zero);
            Assert.That(_consumptionQueries.ItemCheckCount, Is.Zero);
            Assert.That(_consumptionQueries.GetCallCount, Is.Zero);
        });
    }

    [Test]
    public async Task Handle_ZoneNotInOrchard_ReturnsZoneNotFound()
    {
        _orchardQueries.ZoneBelongsToOrchardResult = false;
        var query = new GetMaterialConsumptionQuery(_orchardId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.NotFoundCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(_consumptionQueries.CropSeasonCheckCount, Is.EqualTo(1));
            Assert.That(_consumptionQueries.ItemCheckCount, Is.Zero);
            Assert.That(_consumptionQueries.GetCallCount, Is.Zero);
        });
    }

    [Test]
    public async Task Handle_InventoryItemNotInOrchard_ReturnsInventoryItemNotFound()
    {
        _consumptionQueries.ItemType = null;
        var query = new GetMaterialConsumptionQuery(_orchardId, InventoryItemId: Guid.NewGuid());

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.NotFoundCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(_consumptionQueries.GetCallCount, Is.Zero);
        });
    }

    [Test]
    public async Task Handle_InventoryItemIsTool_ReturnsInvalidItemType()
    {
        _consumptionQueries.ItemType = InventoryItemType.ReusableTool;
        var query = new GetMaterialConsumptionQuery(_orchardId, InventoryItemId: Guid.NewGuid());

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.InvalidItemType.Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Validation));
            Assert.That(_consumptionQueries.GetCallCount, Is.Zero);
        });
    }

    [Test]
    public async Task Handle_NoFilters_SkipsFilterChecksAndReturnsReport()
    {
        var result = await _handler.Handle(new GetMaterialConsumptionQuery(_orchardId), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.SameAs(_consumptionQueries.Response));
            Assert.That(_consumptionQueries.CropSeasonCheckCount, Is.Zero);
            Assert.That(_orchardQueries.ZoneCheckCount, Is.Zero);
            Assert.That(_consumptionQueries.ItemCheckCount, Is.Zero);
            Assert.That(_consumptionQueries.GetCallCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Handle_AllFiltersOwned_PassesAllParametersAndToken()
    {
        using var cts = new CancellationTokenSource();
        var cropSeasonId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var fromDate = new DateOnly(2026, 10, 1);
        var toDate = new DateOnly(2026, 10, 31);
        var query = new GetMaterialConsumptionQuery(_orchardId, cropSeasonId, zoneId, itemId, fromDate, toDate, 2, 50);

        var result = await _handler.Handle(query, cts.Token);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.SameAs(_consumptionQueries.Response));
            Assert.That(_orchardQueries.OwnershipCheckCount, Is.EqualTo(1));
            Assert.That(_orchardQueries.LastOwnershipCheckOwnerId, Is.EqualTo(_ownerId));
            Assert.That(_consumptionQueries.CropSeasonCheckCount, Is.EqualTo(1));
            Assert.That(_orchardQueries.ZoneCheckCount, Is.EqualTo(1));
            Assert.That(_orchardQueries.LastZoneCheckZoneId, Is.EqualTo(zoneId));
            Assert.That(_consumptionQueries.ItemCheckCount, Is.EqualTo(1));
            Assert.That(_consumptionQueries.GetCallCount, Is.EqualTo(1));
            Assert.That(_consumptionQueries.LastOrchardId, Is.EqualTo(_orchardId));
            Assert.That(_consumptionQueries.LastCropSeasonId, Is.EqualTo(cropSeasonId));
            Assert.That(_consumptionQueries.LastZoneId, Is.EqualTo(zoneId));
            Assert.That(_consumptionQueries.LastInventoryItemId, Is.EqualTo(itemId));
            Assert.That(_consumptionQueries.LastFromDate, Is.EqualTo(fromDate));
            Assert.That(_consumptionQueries.LastToDate, Is.EqualTo(toDate));
            Assert.That(_consumptionQueries.LastPageNumber, Is.EqualTo(2));
            Assert.That(_consumptionQueries.LastPageSize, Is.EqualTo(50));
            Assert.That(_consumptionQueries.LastToken, Is.EqualTo(cts.Token));
        });
    }

    private sealed class FakeConsumptionQueries : IMaterialConsumptionQueries
    {
        public bool CropSeasonBelongsResult { get; set; } = true;
        public InventoryItemType? ItemType { get; set; } = InventoryItemType.ConsumableMaterial;
        public int CropSeasonCheckCount { get; private set; }
        public int ItemCheckCount { get; private set; }
        public int GetCallCount { get; private set; }
        public Guid LastOrchardId { get; private set; }
        public Guid? LastCropSeasonId { get; private set; }
        public Guid? LastZoneId { get; private set; }
        public Guid? LastInventoryItemId { get; private set; }
        public DateOnly? LastFromDate { get; private set; }
        public DateOnly? LastToDate { get; private set; }
        public int LastPageNumber { get; private set; }
        public int LastPageSize { get; private set; }
        public CancellationToken LastToken { get; private set; }
        public MaterialConsumptionReportResponse Response { get; } = new(
            null, null, null, null, null, false, 0, 0, 0m, false,
            new PaginatedList<MaterialConsumptionRowResponse>([], 0, 1, 20));

        public Task<bool> CropSeasonBelongsToOrchardAsync(Guid orchardId, Guid cropSeasonId, CancellationToken ct = default)
        {
            CropSeasonCheckCount++;
            return Task.FromResult(CropSeasonBelongsResult);
        }

        public Task<InventoryItemType?> GetInventoryItemTypeAsync(Guid orchardId, Guid inventoryItemId, CancellationToken ct = default)
        {
            ItemCheckCount++;
            return Task.FromResult(ItemType);
        }

        public Task<MaterialConsumptionReportResponse> GetReportAsync(
            Guid orchardId,
            Guid? cropSeasonId,
            Guid? zoneId,
            Guid? inventoryItemId,
            DateOnly? fromDate,
            DateOnly? toDate,
            int pageNumber,
            int pageSize,
            CancellationToken ct = default)
        {
            GetCallCount++;
            LastOrchardId = orchardId;
            LastCropSeasonId = cropSeasonId;
            LastZoneId = zoneId;
            LastInventoryItemId = inventoryItemId;
            LastFromDate = fromDate;
            LastToDate = toDate;
            LastPageNumber = pageNumber;
            LastPageSize = pageSize;
            LastToken = ct;
            return Task.FromResult(Response);
        }
    }
}
