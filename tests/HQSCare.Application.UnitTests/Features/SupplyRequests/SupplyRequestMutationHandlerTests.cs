using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.SupplyRequests;
using HQSCare.Application.Features.SupplyRequests.Commands.CreateSupplyRequest;
using HQSCare.Application.Features.SupplyRequests.Commands.PublishSupplyRequest;
using HQSCare.Application.Features.SupplyRequests.Commands.UpdateSupplyRequest;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using NUnit.Framework;
using HQSCare.Application.Features.SupplyRequests.Contracts;

namespace HQSCare.Application.UnitTests.Features.SupplyRequests;

[TestFixture]
public class SupplyRequestMutationHandlerTests
{
    private sealed class Contracts : IOutputContractRepository
    {
        public OutputContract? Contract { get; set; }
        public Task<OutputContract?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Contract);
        public Task<OutputContract?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Contract);
        public Task AddAsync(OutputContract contract, CancellationToken ct = default) => Task.CompletedTask;
    }
    private sealed class Requests : IOrchardSupplyRequestRepository
    {
        public OrchardSupplyRequest? Request { get; set; }
        public List<OrchardSupplyRequest> Added { get; } = [];
        public Task<OrchardSupplyRequest?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Request);
        public Task<OrchardSupplyRequest?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Request);
        public Task AddAsync(OrchardSupplyRequest request, CancellationToken ct = default)
        {
            Added.Add(request);
            return Task.CompletedTask;
        }
        public void Remove(OrchardSupplyRequest request) => Request = null;
        public void MarkUpdated(OrchardSupplyRequest request) { }
    }
    private sealed class Store : ISupplyRequestMutationStore
    {
        public int Snapshots { get; private set; }
        public Task<Guid?> ResolveContractIdAsync(Guid requestId, CancellationToken ct) => Task.FromResult<Guid?>(null);
        public Task StagePublishedRecipientsAsync(Guid requestId, Guid actorId, DateTimeOffset occurredAt, CancellationToken ct)
        {
            Snapshots++;
            return Task.CompletedTask;
        }
        public Task StageChangedRecipientsAsync(Guid requestId, Guid actorId, DateTimeOffset occurredAt, string message, CancellationToken ct) =>
            Task.CompletedTask;
    }
    private sealed class Catalog : ISupplyRequestQueries
    {
        public Dictionary<Guid, SupplyRequestItemCatalogResponse> Entries { get; } = [];
        public Task<SupplyRequestDetailResponse?> GetDetailAsync(Guid id, Guid actorId, bool representative, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PaginatedList<SupplyRequestDetailResponse>> GetPagedAsync(Guid actorId, bool representative,
            SupplyRequestStatus? status, int pageNumber, int pageSize, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, SupplyRequestItemCatalogResponse>> GetItemCatalogAsync(IReadOnlyCollection<Guid> contractItemIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyDictionary<Guid, SupplyRequestItemCatalogResponse>>(
                contractItemIds.ToDictionary(id => id, id => Entries[id]));
    }
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 11, 17, 8, 0, 0, TimeSpan.Zero);
    }
    private Contracts _contracts = null!;
    private Requests _requests = null!;
    private Store _store = null!;
    private FakeChangeHistoryRepository _histories = null!;
    private FakeCurrentUser _actor = null!;
    private Catalog _catalog = null!;
    private Guid _itemId;
    private readonly DateOnly _day = new(2026, 11, 17);

    [SetUp]
    public void SetUp()
    {
        _contracts = new Contracts { Contract = OutputContract.Create("UNIT-SUPPLY", "Buyer", _day, _day.AddMonths(1)).Value };
        _itemId = _contracts.Contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade A", 100m, 1m, _day.AddDays(10)).Value.Id;
        _requests = new Requests();
        _store = new Store();
        _histories = new FakeChangeHistoryRepository();
        _actor = new FakeCurrentUser(Guid.NewGuid());
        _catalog = new Catalog();
        _catalog.Entries[_itemId] = new SupplyRequestItemCatalogResponse(Guid.NewGuid(), "Pomelo", null, null, Guid.NewGuid(), "Kilogram", "KG");
    }

    [Test]
    public async Task Create_Valid_ResponseItemsCarryCatalogNames()
    {
        var command = new CreateSupplyRequestCommand(_contracts.Contract!.Id, "DRAFT", null,
            [new CreateSupplyRequestItem(_itemId, 10m, "Grade A", _day, _day.AddDays(1))]);

        var result = await new CreateSupplyRequestCommandHandler(_contracts, _requests, _histories, _actor,
            new FakeClientIpProvider("198.51.100.42"), new Clock(), _catalog).Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var item = result.Value.Items.Single();
        Assert.Multiple(() =>
        {
            Assert.That(item.FruitTypeName, Is.EqualTo("Pomelo"));
            Assert.That(item.VarietyName, Is.Null);
            Assert.That(item.UnitName, Is.EqualTo("Kilogram"));
            Assert.That(item.UnitCode, Is.EqualTo("KG"));
        });
    }

    // GBR-163: an item measured in kilograms takes two decimals; the same quantity is fine for one measured in tonnes.
    [TestCase("KG", false)]
    [TestCase("TAN", true)]
    public async Task Create_QuantityWithThreeDecimals_IsAcceptedForTonnesOnly(string unitCode, bool accepted)
    {
        _catalog.Entries[_itemId] = _catalog.Entries[_itemId] with { UnitCode = unitCode };
        var result = await new CreateSupplyRequestCommandHandler(_contracts, _requests, _histories, _actor, new FakeClientIpProvider("198.51.100.42"),
            new Clock(), _catalog).Handle(new CreateSupplyRequestCommand(_contracts.Contract!.Id, "DRAFT", null,
                [new CreateSupplyRequestItem(_itemId, 1.234m, "Grade A", _day, _day.AddDays(1))]), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.EqualTo(accepted));
        Assert.That(_requests.Added, Has.Count.EqualTo(accepted ? 1 : 0));
        if (!accepted)
        {
            var failure = ((HQSCare.Application.Common.Validation.ValidationError)result.Error).ValidationErrors.Single();
            Assert.That((failure.Field, failure.Code), Is.EqualTo(("items[0].quantityNeeded", "OrchardSupplyRequest.Items.InvalidValue")));
        }
    }

    // GBR-121: an ended contract takes no new supply request.
    [Test]
    public async Task Create_EndedContract_DoesNotStageWrites()
    {
        Assert.That(_contracts.Contract!.CloseShort(_day, "The buyer stopped", false, null, DateTimeOffset.UtcNow).IsSuccess, Is.True);
        var result = await new CreateSupplyRequestCommandHandler(_contracts, _requests, _histories, _actor,
            new FakeClientIpProvider("198.51.100.42"), new Clock(), _catalog).Handle(new CreateSupplyRequestCommand(_contracts.Contract.Id, "DRAFT", null,
            [new CreateSupplyRequestItem(_itemId, 10m, "Grade A", _day, _day.AddDays(1), 9_000m)]), CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error?.Code, Is.EqualTo("OutputContract.ContractNotOpen"));
            Assert.That(_requests.Added, Is.Empty);
            Assert.That(_histories.Histories, Is.Empty);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Create_MissingContractOrForeignItem_DoesNotStageWrites(bool foreignItem)
    {
        var contractId = _contracts.Contract!.Id;
        if (!foreignItem)
        {
            _contracts.Contract = null;
        }
        var command = new CreateSupplyRequestCommand(contractId, "DRAFT", null,
            [new CreateSupplyRequestItem(foreignItem ? Guid.NewGuid() : _itemId, 10m, "Grade A", _day, _day.AddDays(1))]);
        var result = await new CreateSupplyRequestCommandHandler(_contracts, _requests, _histories, _actor,
            new FakeClientIpProvider("198.51.100.42"), new Clock(), _catalog).Handle(command, CancellationToken.None);
        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo("OutputContract.NotFound"));
            Assert.That(_requests.Added, Is.Empty);
            Assert.That(_histories.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Create_Valid_StagesDraftAndTrustedActorHistory()
    {
        var command = new CreateSupplyRequestCommand(_contracts.Contract!.Id, "DRAFT", "Note",
            [new CreateSupplyRequestItem(_itemId, 10m, "Grade A", _day, _day.AddDays(1))]);
        var result = await new CreateSupplyRequestCommandHandler(_contracts, _requests, _histories, _actor,
            new FakeClientIpProvider("198.51.100.42"), new Clock(), _catalog).Handle(command, CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_requests.Added, Has.Count.EqualTo(1));
            Assert.That(_histories.Histories, Has.Count.EqualTo(1));
            Assert.That(_histories.Histories[0].ChangedBy, Is.EqualTo(_actor.Id));
            Assert.That(_histories.Histories[0].ClientIp, Is.EqualTo("198.51.100.42"));
            Assert.That(result.Value.Items, Has.Count.EqualTo(1));
        });
    }

    [TestCase("stale", "Common.ConcurrencyConflict")]
    [TestCase("published", "OrchardSupplyRequest.InvalidStatusTransition")]
    [TestCase("expired", "OrchardSupplyRequest.ResponseDeadlineExpired")]
    public async Task Publish_InvalidState_DoesNotStageSnapshotOrHistory(string variant, string code)
    {
        var request = OrchardSupplyRequest.Create(_contracts.Contract!.Id, "DRAFT").Value;
        request.AddItem(_itemId, 10m, "Grade A", variant == "expired" ? _day.AddDays(-1) : _day, _day.AddDays(1));
        if (variant == "published")
        {
            request.Publish(_day);
        }
        _requests.Request = request;
        var result = await new PublishSupplyRequestCommandHandler(_requests, _contracts, _store, _histories, _actor,
            new FakeClientIpProvider("198.51.100.42"), new Clock(), _catalog).Handle(new PublishSupplyRequestCommand(request.Id,
                variant == "stale" ? new byte[8] : request.RowVersion), CancellationToken.None);
        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(code));
            Assert.That(_store.Snapshots, Is.Zero);
            Assert.That(_histories.Histories, Is.Empty);
        });
    }

    [TestCase("stale", "Common.ConcurrencyConflict")]
    [TestCase("foreign", "OrchardSupplyRequest.NotFound")]
    [TestCase("published", "OrchardSupplyRequest.InvalidStatusTransition")]
    public async Task Update_InvalidRequest_DoesNotMutateOrStageHistory(string variant, string code)
    {
        var request = OrchardSupplyRequest.Create(_contracts.Contract!.Id, "DRAFT", "Original").Value;
        var item = request.AddItem(_itemId, 10m, "Grade A", _day, _day.AddDays(1)).Value;
        if (variant == "published")
        {
            request.Publish(_day);
        }
        _requests.Request = request;
        var result = await new UpdateSupplyRequestCommandHandler(_requests, _contracts, _histories, _actor,
            new FakeClientIpProvider("198.51.100.42"), new Clock(), _catalog).Handle(new UpdateSupplyRequestCommand(request.Id,
                variant == "stale" ? new byte[8] : request.RowVersion, "Changed",
                [new UpdateSupplyRequestItem(variant == "foreign" ? Guid.NewGuid() : item.Id, _itemId, 99m,
                    "Changed", _day, _day.AddDays(1))]), CancellationToken.None);
        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(code));
            Assert.That(item.QuantityNeeded, Is.EqualTo(10m));
            Assert.That(request.Notes, Is.EqualTo("Original"));
            Assert.That(_histories.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Update_Valid_PreservesIdAndStagesAudit()
    {
        var request = OrchardSupplyRequest.Create(_contracts.Contract!.Id, "DRAFT").Value;
        var item = request.AddItem(_itemId, 10m, "Grade A", _day, _day.AddDays(1)).Value;
        _requests.Request = request;
        var result = await new UpdateSupplyRequestCommandHandler(_requests, _contracts, _histories, _actor,
            new FakeClientIpProvider("198.51.100.42"), new Clock(), _catalog).Handle(new UpdateSupplyRequestCommand(request.Id,
                request.RowVersion, "Changed", [new UpdateSupplyRequestItem(item.Id, _itemId, 99m, "Changed", _day, _day.AddDays(1))]), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Items.Single().Id, Is.EqualTo(item.Id));
        Assert.That(item.QuantityNeeded, Is.EqualTo(99m));
        Assert.That(_histories.Histories.Single().Action, Is.EqualTo("Update"));
    }

    [Test]
    public async Task Publish_ValidToday_StagesSnapshotAndStatusChangeHistory()
    {
        var request = OrchardSupplyRequest.Create(_contracts.Contract!.Id, "DRAFT").Value;
        request.AddItem(_itemId, 10m, "Grade A", _day, _day.AddDays(1), 9_000m);
        _requests.Request = request;
        var result = await new PublishSupplyRequestCommandHandler(_requests, _contracts, _store, _histories, _actor,
            new FakeClientIpProvider("198.51.100.42"), new Clock(), _catalog).Handle(new PublishSupplyRequestCommand(request.Id, request.RowVersion), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(request.Status, Is.EqualTo(HQSCare.Domain.Enums.SupplyRequestStatus.Published));
            Assert.That(request.PublishedDate, Is.EqualTo(_day));
            Assert.That(_store.Snapshots, Is.EqualTo(1));
            Assert.That(_histories.Histories.Single().Action, Is.EqualTo("StatusChange"));
        });
    }
}
