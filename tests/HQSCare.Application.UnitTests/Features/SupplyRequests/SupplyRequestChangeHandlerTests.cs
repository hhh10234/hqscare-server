using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.SupplyRequests;
using HQSCare.Application.Features.SupplyRequests.Commands.ChangeSupplyRequest;
using HQSCare.Application.Features.SupplyRequests.Commands.CloseSupplyRequest;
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

// FE-02 AMENDMENT-v0.5 §2: post-publish changes, early close and member purchase price.
[TestFixture]
public class SupplyRequestChangeHandlerTests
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
        public int Updated { get; private set; }
        public Task<OrchardSupplyRequest?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Request);
        public Task<OrchardSupplyRequest?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Request);
        public Task AddAsync(OrchardSupplyRequest request, CancellationToken ct = default) => Task.CompletedTask;
        public void Remove(OrchardSupplyRequest request) => Request = null;
        public void MarkUpdated(OrchardSupplyRequest request) => Updated++;
    }

    private sealed class Store : ISupplyRequestMutationStore
    {
        public List<string> Messages { get; } = [];
        public Task<Guid?> ResolveContractIdAsync(Guid requestId, CancellationToken ct) => Task.FromResult<Guid?>(null);
        public Task StagePublishedRecipientsAsync(Guid requestId, Guid actorId, DateTimeOffset occurredAt, CancellationToken ct) => Task.CompletedTask;
        public Task StageChangedRecipientsAsync(Guid requestId, Guid actorId, DateTimeOffset occurredAt, string message, CancellationToken ct)
        {
            Messages.Add(message);
            return Task.CompletedTask;
        }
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
            => Task.FromResult<IReadOnlyDictionary<Guid, SupplyRequestItemCatalogResponse>>(contractItemIds.ToDictionary(id => id, id => Entries[id]));
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 5, 1, 0, 0, TimeSpan.Zero);
    }

    private readonly DateOnly _today = new(2026, 12, 5);
    private Contracts _contracts = null!;
    private Requests _requests = null!;
    private Store _store = null!;
    private Catalog _catalog = null!;
    private FakeChangeHistoryRepository _histories = null!;
    private FakeCurrentUser _actor = null!;
    private Guid _contractItemId;

    [SetUp]
    public void SetUp()
    {
        _contracts = new Contracts { Contract = OutputContract.Create("UNIT-CHANGE", "Buyer", _today, _today.AddMonths(1)).Value };
        _contractItemId = _contracts.Contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade A", 100m, 1m, _today.AddDays(20)).Value.Id;
        _requests = new Requests();
        _store = new Store();
        _catalog = new Catalog();
        _catalog.Entries[_contractItemId] = new SupplyRequestItemCatalogResponse(Guid.NewGuid(), "Pomelo", null, null, Guid.NewGuid(), "Kilogram", "KG");
        _histories = new FakeChangeHistoryRepository();
        _actor = new FakeCurrentUser(Guid.NewGuid());
    }

    private (OrchardSupplyRequest Request, SupplyRequestItem Item) SeedPublished()
    {
        var request = OrchardSupplyRequest.Create(_contracts.Contract!.Id, "SR-07").Value;
        var item = request.AddItem(_contractItemId, 10m, "Grade A", _today.AddDays(5), _today.AddDays(15), 12_000m).Value;
        request.Publish(_today);
        _requests.Request = request;
        return (request, item);
    }

    private ChangeSupplyRequestCommandHandler ChangeHandler() => new(_requests, _contracts, _store, _histories, _actor,
        new FakeClientIpProvider("198.51.100.42"), new Clock(), _catalog);

    private CloseSupplyRequestCommandHandler CloseHandler() => new(_requests, _contracts, _store, _histories, _actor,
        new FakeClientIpProvider("198.51.100.42"), new Clock(), _catalog);

    [Test]
    public async Task Change_Valid_AppliesStagesItemHistoryAndMessage()
    {
        var (request, item) = SeedPublished();
        var result = await ChangeHandler().Handle(new ChangeSupplyRequestCommand(request.Id, request.RowVersion, "  Buyer needs more  ",
            [new ChangeSupplyRequestItem(item.Id, _today.AddDays(8), 15m, null, null)]), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        var history = _histories.Histories.Single();
        Assert.Multiple(() =>
        {
            Assert.That(item.QuantityNeeded, Is.EqualTo(15m));
            Assert.That(result.Value.Items.Single().MemberPurchasePrice, Is.EqualTo(12_000m));
            Assert.That(_requests.Updated, Is.EqualTo(1));
            Assert.That(history.EntityType, Is.EqualTo("SupplyRequestItem"));
            Assert.That(history.EntityId, Is.EqualTo(item.Id));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo("ResponseDeadline,QuantityNeeded"));
            Assert.That(history.Reason, Is.EqualTo("Buyer needs more"));
            Assert.That(history.ChangedBy, Is.EqualTo(_actor.Id));
            Assert.That(_store.Messages.Single(), Is.EqualTo(
                "Supply request SR-07 has been updated: Pomelo: response deadline extended to 2026-12-13, quantity increased from 10 KG to 15 KG."));
        });
    }

    [Test]
    public async Task Change_DeliveryDeadline_TellsTheOldAndNewDayAndKeepsHistory()
    {
        var (request, item) = SeedPublished();
        var result = await ChangeHandler().Handle(new ChangeSupplyRequestCommand(request.Id, request.RowVersion, "Agreed with the orchards",
            [new ChangeSupplyRequestItem(item.Id, null, null, null, null, DeliveryDeadline: _today.AddDays(18))]), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        var history = _histories.Histories.Single();
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Items.Single().DeliveryDeadline, Is.EqualTo(_today.AddDays(18)));
            Assert.That(history.ChangedFields, Is.EqualTo("DeliveryDeadline"));
            Assert.That(history.OldValues, Does.Contain("\"DeliveryDeadline\":\"2026-12-20\""));
            Assert.That(history.NewValues, Does.Contain("\"DeliveryDeadline\":\"2026-12-23\""));
            Assert.That(_store.Messages.Single(), Is.EqualTo(
                "Supply request SR-07 has been updated: Pomelo: delivery deadline moved from 2026-12-20 to 2026-12-23."));
        });
    }

    [Test]
    public async Task Change_CriteriaAndPrice_MessageAsksToReconfirm()
    {
        var (request, item) = SeedPublished();
        var result = await ChangeHandler().Handle(new ChangeSupplyRequestCommand(request.Id, request.RowVersion, "Reason",
            [new ChangeSupplyRequestItem(item.Id, null, 8m, "Grade B", 13_500.5m)]), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        var history = _histories.Histories.Single();
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Items.Single().TermsVersion, Is.EqualTo(2));
            Assert.That(history.ChangedFields, Is.EqualTo("QuantityNeeded,QualityCriteria,MemberPurchasePrice,TermsVersion"));
            Assert.That(history.OldValues, Does.Contain("\"TermsVersion\":1"));
            Assert.That(history.NewValues, Does.Contain("\"TermsVersion\":2"));
            Assert.That(_store.Messages.Single(), Is.EqualTo("Supply request SR-07 has been updated; orchards that committed to an item marked " +
                "\"reconfirm\" must reconfirm their commitment: Pomelo (reconfirm): quantity reduced from 10 KG to 8 KG, " +
                "quality criteria changed, member purchase price changed from 12000 to 13500.5."));
        });
    }

    [Test]
    public async Task Change_QuantityOnly_KeepsVersionAndPlainMessage()
    {
        var (request, item) = SeedPublished();
        var result = await ChangeHandler().Handle(new ChangeSupplyRequestCommand(request.Id, request.RowVersion, "Reason",
            [new ChangeSupplyRequestItem(item.Id, null, 5m, null, null)]), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.TermsVersion, Is.EqualTo(1));
            Assert.That(_histories.Histories.Single().ChangedFields, Is.EqualTo("QuantityNeeded"));
            Assert.That(_store.Messages.Single(), Is.EqualTo("Supply request SR-07 has been updated: Pomelo: quantity reduced from 10 KG to 5 KG."));
        });
    }

    [TestCase("stale", "Common.ConcurrencyConflict")]
    [TestCase("ended", "OutputContract.ContractNotOpen")]
    [TestCase("missing", "OrchardSupplyRequest.NotFound")]
    public async Task Change_Rejected_DoesNotMutateOrStage(string variant, string code)
    {
        var (request, item) = SeedPublished();
        if (variant == "ended")
        {
            _contracts.Contract!.Cancel("Buyer cancelled", false, new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero));
        }
        if (variant == "missing")
        {
            _requests.Request = null;
        }
        var result = await ChangeHandler().Handle(new ChangeSupplyRequestCommand(request.Id, variant == "stale" ? new byte[8] : request.RowVersion,
            "Reason", [new ChangeSupplyRequestItem(item.Id, null, 5m, null, null)]), CancellationToken.None);
        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(code));
            Assert.That(item.QuantityNeeded, Is.EqualTo(10m));
            Assert.That(_histories.Histories, Is.Empty);
            Assert.That(_store.Messages, Is.Empty);
            Assert.That(_requests.Updated, Is.Zero);
        });
    }

    [Test]
    public async Task Close_Published_ClosesWithStatusHistoryAndMessage()
    {
        var (request, _) = SeedPublished();
        var result = await CloseHandler().Handle(new CloseSupplyRequestCommand(request.Id, request.RowVersion, " Enough supply "), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        var history = _histories.Histories.Single();
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Status, Is.EqualTo(SupplyRequestStatus.Closed));
            Assert.That(request.ClosureReason, Is.EqualTo("Enough supply"));
            Assert.That(history.Action, Is.EqualTo("StatusChange"));
            Assert.That(history.Reason, Is.EqualTo("Enough supply"));
            Assert.That(_store.Messages.Single(), Is.EqualTo(
                "Supply request SR-07 has been updated: the request has been closed and no longer accepts commitments."));
        });
    }

    [TestCase("closed", "OrchardSupplyRequest.AlreadyClosed")]
    [TestCase("draft", "OrchardSupplyRequest.InvalidStatusTransition")]
    public async Task Close_NotPublished_Rejected(string variant, string code)
    {
        var request = OrchardSupplyRequest.Create(_contracts.Contract!.Id, "SR-08").Value;
        request.AddItem(_contractItemId, 10m, "Grade A", _today, _today, 1m);
        if (variant == "closed")
        {
            request.Publish(_today);
            request.ClosePublished("Earlier", DateTimeOffset.UnixEpoch);
        }
        _requests.Request = request;
        var result = await CloseHandler().Handle(new CloseSupplyRequestCommand(request.Id, request.RowVersion, "Again"), CancellationToken.None);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(code));
        Assert.That(_store.Messages, Is.Empty);
        Assert.That(_histories.Histories, Is.Empty);
    }

    [Test]
    public async Task Publish_ItemWithoutPrice_RejectedAsRequired()
    {
        var request = OrchardSupplyRequest.Create(_contracts.Contract!.Id, "SR-09").Value;
        request.AddItem(_contractItemId, 10m, "Grade A", _today, _today);
        _requests.Request = request;
        var result = await new PublishSupplyRequestCommandHandler(_requests, _contracts, _store, _histories, _actor,
            new FakeClientIpProvider("198.51.100.42"), new Clock(), _catalog).Handle(new PublishSupplyRequestCommand(request.Id, request.RowVersion),
            CancellationToken.None);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("SupplyRequestItem.MemberPurchasePriceRequired"));
        Assert.That(request.Status, Is.EqualTo(SupplyRequestStatus.Draft));
    }

    [Test]
    public void ChangeValidator_Boundaries()
    {
        var validator = new ChangeSupplyRequestCommandValidator();
        var id = Guid.NewGuid();
        static string[] Codes(FluentValidation.Results.ValidationResult r) => r.Errors.Select(e => e.ErrorCode).Distinct().ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(validator.Validate(new ChangeSupplyRequestCommand(id, new byte[8], new string('r', 500),
                [new ChangeSupplyRequestItem(Guid.NewGuid(), null, 1.001m, null, 0.01m)])).IsValid, Is.True);
            Assert.That(validator.Validate(new ChangeSupplyRequestCommand(id, new byte[8], "Reason",
                [new ChangeSupplyRequestItem(Guid.NewGuid(), null, null, null, null, DeliveryDeadline: _today)])).IsValid, Is.True);
            Assert.That(Codes(validator.Validate(new ChangeSupplyRequestCommand(id, [], " ", []))), Is.SupersetOf((string[])
                ["OrchardSupplyRequest.RowVersion.Required", "OrchardSupplyRequest.Reason.Required", "OrchardSupplyRequest.Items.Required"]));
            Assert.That(Codes(validator.Validate(new ChangeSupplyRequestCommand(id, new byte[8], new string('r', 501),
                [new ChangeSupplyRequestItem(Guid.NewGuid(), null, 1m, null, null)]))), Is.EqualTo((string[])["OrchardSupplyRequest.Reason.TooLong"]));
            var itemId = Guid.NewGuid();
            foreach (var line in new[]
            {
                new ChangeSupplyRequestItem(null, null, 1m, null, null),
                new ChangeSupplyRequestItem(Guid.NewGuid(), null, null, null, null),
                new ChangeSupplyRequestItem(Guid.NewGuid(), null, 0m, null, null),
                new ChangeSupplyRequestItem(Guid.NewGuid(), null, 1.0001m, null, null),
                new ChangeSupplyRequestItem(Guid.NewGuid(), null, null, "  ", null),
                new ChangeSupplyRequestItem(Guid.NewGuid(), null, null, new string('q', 1001), null),
                new ChangeSupplyRequestItem(Guid.NewGuid(), null, null, null, -1m),
                new ChangeSupplyRequestItem(Guid.NewGuid(), null, null, null, 1.001m)
            })
            {
                Assert.That(Codes(validator.Validate(new ChangeSupplyRequestCommand(id, new byte[8], "Reason", [line]))),
                    Is.EqualTo((string[])["OrchardSupplyRequest.Items.InvalidValue"]), line.ToString());
            }
            Assert.That(Codes(validator.Validate(new ChangeSupplyRequestCommand(id, new byte[8], "Reason",
                [new ChangeSupplyRequestItem(itemId, null, 1m, null, null), new ChangeSupplyRequestItem(itemId, null, 2m, null, null)]))),
                Is.EqualTo((string[])["OrchardSupplyRequest.Items.InvalidValue"]));
        });
    }

    [Test]
    public void CloseValidator_Boundaries()
    {
        var validator = new CloseSupplyRequestCommandValidator();
        Assert.Multiple(() =>
        {
            Assert.That(validator.Validate(new CloseSupplyRequestCommand(Guid.NewGuid(), new byte[8], new string('r', 500))).IsValid, Is.True);
            Assert.That(validator.Validate(new CloseSupplyRequestCommand(Guid.NewGuid(), new byte[8], null)).Errors.Single().ErrorCode,
                Is.EqualTo("OrchardSupplyRequest.Reason.Required"));
            Assert.That(validator.Validate(new CloseSupplyRequestCommand(Guid.NewGuid(), new byte[8], new string('r', 501))).Errors.Single().ErrorCode,
                Is.EqualTo("OrchardSupplyRequest.Reason.TooLong"));
        });
    }

    // UC-024 Step 3.1 (MSG-07): a draft without one of its required values is refused before the handler runs.
    [TestCase("valid", null)]
    [TestCase("code", "OrchardSupplyRequest.RequestCode.Required")]
    [TestCase("items", "OrchardSupplyRequest.Items.Required")]
    [TestCase("quantity", "OrchardSupplyRequest.Items.InvalidValue")]
    [TestCase("criteria", "OrchardSupplyRequest.Items.InvalidValue")]
    [TestCase("response", "OrchardSupplyRequest.Items.InvalidValue")]
    [TestCase("delivery", "OrchardSupplyRequest.Items.InvalidValue")]
    [TestCase("order", "SupplyRequestItem.ResponseDeadline.ExceedsDelivery")]
    public void CreateValidator_ReportsTheMissingValue(string missing, string? code)
    {
        var item = new CreateSupplyRequestItem(Guid.NewGuid(), missing == "quantity" ? 0m : 1m, missing == "criteria" ? " " : "Grade A",
            missing == "response" ? null : missing == "order" ? _today.AddDays(1) : _today, missing == "delivery" ? null : _today, 10_000m);
        var result = new CreateSupplyRequestCommandValidator().Validate(new CreateSupplyRequestCommand(Guid.NewGuid(), missing == "code" ? " " : "SR", null,
            missing == "items" ? [] : [item]));
        Assert.That(result.IsValid, Is.EqualTo(code is null));
        Assert.That(result.Errors.Select(e => e.ErrorCode).Distinct(), Is.EqualTo(code is null ? Array.Empty<string>() : [code]));
    }

    [TestCase(null, false)]
    [TestCase("-1", false)]
    [TestCase("1.001", false)]
    [TestCase("0", false)]
    [TestCase("0.01", true)]
    [TestCase("12000.5", true)]
    public void DraftValidators_RequireValidMemberPurchasePrice(string? price, bool valid)
    {
        decimal? value = price is null ? null : decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture);
        var create = new CreateSupplyRequestCommandValidator().Validate(new CreateSupplyRequestCommand(Guid.NewGuid(), "SR", null,
            [new CreateSupplyRequestItem(Guid.NewGuid(), 1m, "Grade A", _today, _today, value)]));
        var update = new UpdateSupplyRequestCommandValidator().Validate(new UpdateSupplyRequestCommand(Guid.NewGuid(), new byte[8], null,
            [new UpdateSupplyRequestItem(null, Guid.NewGuid(), 1m, "Grade A", _today, _today, value)]));
        Assert.That(create.IsValid, Is.EqualTo(valid));
        Assert.That(update.IsValid, Is.EqualTo(valid));
        if (!valid)
        {
            Assert.That(create.Errors.Select(e => e.ErrorCode), Is.All.EqualTo("OrchardSupplyRequest.Items.InvalidValue"));
        }
    }
}
