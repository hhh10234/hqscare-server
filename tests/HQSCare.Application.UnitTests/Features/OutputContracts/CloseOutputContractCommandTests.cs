using System.Reflection;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Application.Features.OutputContracts.Commands.CancelOutputContract;
using HQSCare.Application.Features.OutputContracts.Commands.CloseShortOutputContract;
using HQSCare.Application.Features.OutputContracts.Commands.CompleteOutputContract;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using NUnit.Framework;
using HQSCare.Application.Features.OutputContracts.Validation;

namespace HQSCare.Application.UnitTests.Features.OutputContracts;

[TestFixture]
public sealed class CloseOutputContractCommandTests
{
    // 2026-11-29 03:00 UTC is 10:00 on 2026-11-29 in Vietnam.
    private static readonly DateTimeOffset _now = new(2026, 11, 29, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly _todayVietnam = new(2026, 11, 29);
    private static readonly byte[] _version = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly Guid _upload = Guid.NewGuid();
    private const string Reason = "Buyer reduced the agreement";
    private static readonly string[] _closeShortHistoryTypes =
        ["OutputContract", "ContractItem", "ContractItem", "OrchardSupplyRequest", "OrchardSupplyRequest", "SupplementaryRequest"];

    private OutputContract _contract = null!;
    private ContractItem _first = null!;
    private ContractItem _second = null!;
    private OrchardSupplyRequest _draft = null!;
    private OrchardSupplyRequest _published = null!;
    private SupplementaryRequest _supplementary = null!;
    private Repository _repository = null!;
    private Reads _reads = null!;
    private Claims _claims = null!;
    private ClosureStore _store = null!;
    private FakeChangeHistoryRepository _history = null!;
    private FakeCurrentUser _actor = null!;

    [SetUp]
    public void SetUp()
    {
        _contract = OutputContract.Create("CLOSE-UNIT", "Private Buyer", _todayVietnam.AddDays(-10), _todayVietnam.AddMonths(1)).Value;
        _first = _contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade A", 100m, 10m, _todayVietnam.AddDays(5)).Value;
        _second = _contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade B", 50m, 10m, _todayVietnam.AddDays(5)).Value;
        typeof(OutputContract).GetProperty(nameof(OutputContract.RowVersion))!.SetValue(_contract, _version);
        _draft = OrchardSupplyRequest.Create(_contract.Id, "REQ-DRAFT").Value;
        _published = OrchardSupplyRequest.Create(_contract.Id, "REQ-PUBLISHED").Value;
        Assert.That(_published.Publish(_todayVietnam.AddDays(-5)).IsSuccess, Is.True);
        var requests = (List<OrchardSupplyRequest>)typeof(OutputContract)
            .GetField("_supplyRequests", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_contract)!;
        requests.AddRange([_draft, _published]);
        _supplementary = SupplementaryRequest.Create(_first.Id, Guid.NewGuid(), 10m, _todayVietnam.AddDays(-2), _todayVietnam.AddDays(3),
            60m, 100m, "Deliver to the cooperative warehouse").Value;
        _repository = new Repository { Contract = _contract };
        _reads = new Reads { State = new(new Dictionary<Guid, decimal> { [_first.Id] = 60m, [_second.Id] = 50m }, false, true) };
        _claims = new Claims();
        _store = new ClosureStore();
        _store.Open.Add(_supplementary);
        _history = new FakeChangeHistoryRepository();
        _actor = new FakeCurrentUser(Guid.NewGuid());
    }

    private CloseShortOutputContractCommand CloseShort() => new(_contract.Id, _version, Reason, _todayVietnam,
        [new BuyerDeliveryInput(_first.Id, 60m), new BuyerDeliveryInput(_second.Id, 50m)], [_upload], _upload,
        new Dictionary<string, string> { [_upload.ToString("D")] = "AAAAAAAAB9E=" });

    private CancelOutputContractCommand Cancel() => new(_contract.Id, _version, Reason);

    private CloseShortOutputContractCommandHandler CloseShortHandler() => new(_repository, _reads, _claims, _store, _history, _actor,
        new FakeClientIpProvider("198.51.100.7"), new FixedTime(_now));

    private CancelOutputContractCommandHandler CancelHandler() => new(_repository, _reads, _store, _history, _actor,
        new FakeClientIpProvider("198.51.100.7"), new FixedTime(_now));

    private static CloseShortOutputContractCommandValidator CloseShortValidator() => new(new FixedTime(_now));

    [Test]
    public void CloseShortValidator_ValidCommandWithAndWithoutDocuments_HasNoErrors()
    {
        CloseShortValidator().TestValidate(CloseShort()).ShouldNotHaveAnyValidationErrors();
        CloseShortValidator().TestValidate(CloseShort() with
        {
            FinalUploadIds = [], PrimaryFinalUploadId = null, UploadRowVersions = new Dictionary<string, string>()
        }).ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(null, OutputContractValidationCodes.ReasonRequired)]
    [TestCase("   ", OutputContractValidationCodes.ReasonRequired)]
    [TestCase("501", OutputContractValidationCodes.ReasonTooLong)]
    public void Validators_InvalidReason_UseReasonCodes(string? reason, string code)
    {
        var value = reason == "501" ? new string('r', 501) : reason;
        CloseShortValidator().TestValidate(CloseShort() with { Reason = value })
            .ShouldHaveValidationErrorFor(x => x.Reason).WithErrorCode(code);
        new CancelOutputContractCommandValidator().TestValidate(Cancel() with { Reason = value })
            .ShouldHaveValidationErrorFor(x => x.Reason).WithErrorCode(code);
    }

    [Test]
    public void Validators_ReasonOf500Characters_IsAccepted()
    {
        var reason = new string('r', 500);
        CloseShortValidator().TestValidate(CloseShort() with { Reason = reason }).ShouldNotHaveValidationErrorFor(x => x.Reason);
        new CancelOutputContractCommandValidator().TestValidate(Cancel() with { Reason = reason }).ShouldNotHaveValidationErrorFor(x => x.Reason);
    }

    [Test]
    public void CloseShortValidator_InvalidParts_UseFieldCodes()
    {
        var result = CloseShortValidator().TestValidate(CloseShort() with
        {
            RowVersion = [], HandoverDate = _todayVietnam.AddDays(1),
            BuyerDeliveries = [new BuyerDeliveryInput(_first.Id, -1m), new BuyerDeliveryInput(_first.Id, 1.00001m)]
        });

        result.ShouldHaveValidationErrorFor(x => x.RowVersion).WithErrorCode(OutputContractValidationCodes.RowVersionRequired);
        result.ShouldHaveValidationErrorFor(x => x.HandoverDate).WithErrorCode(OutputContractValidationCodes.HandoverDateInFuture);
        result.ShouldHaveValidationErrorFor(x => x.BuyerDeliveries).WithErrorCode(OutputContractValidationCodes.BuyerDeliveriesInvalidValue);
        CloseShortValidator().TestValidate(CloseShort() with { HandoverDate = null })
            .ShouldHaveValidationErrorFor(x => x.HandoverDate).WithErrorCode(OutputContractValidationCodes.HandoverDateRequired);
        CloseShortValidator().TestValidate(CloseShort() with { BuyerDeliveries = [] })
            .ShouldHaveValidationErrorFor(x => x.BuyerDeliveries).WithErrorCode(OutputContractValidationCodes.BuyerDeliveriesRequired);
        CloseShortValidator().TestValidate(CloseShort() with { PrimaryFinalUploadId = Guid.NewGuid() })
            .ShouldHaveValidationErrorFor(x => x.PrimaryFinalUploadId).WithErrorCode(OutputContractValidationCodes.PrimaryFinalUploadIdNotInFinalUploads);
        CloseShortValidator().TestValidate(CloseShort() with { FinalUploadIds = [], UploadRowVersions = new Dictionary<string, string>() })
            .ShouldHaveValidationErrorFor(x => x.PrimaryFinalUploadId).WithErrorCode(OutputContractValidationCodes.PrimaryFinalUploadIdNotInFinalUploads);
    }

    [Test]
    public async Task CloseShortHandler_Valid_ClosesContractRequestsAndSupplementaryWithAuditAndNotification()
    {
        var result = await CloseShortHandler().Handle(CloseShort(), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var primary = _claims.Claimed.Single().AttachmentId;
        Assert.Multiple(() =>
        {
            Assert.That(_contract.Status, Is.EqualTo(OutputContractStatus.ClosedShort));
            Assert.That(_contract.PrimaryFinalAttachmentId, Is.EqualTo(primary));
            Assert.That(_draft.Status, Is.EqualTo(SupplyRequestStatus.Closed));
            Assert.That(_published.Status, Is.EqualTo(SupplyRequestStatus.Closed));
            Assert.That(_published.ClosureReason, Is.EqualTo(Reason));
            Assert.That(_supplementary.Status, Is.EqualTo(SupplementaryRequestStatus.Closed));
            Assert.That(_claims.LastPurpose, Is.EqualTo(ContractDocumentPurpose.FinalDeliveryReceipt));
            Assert.That(_store.StagedFor, Is.EqualTo([(_contract.Id, _actor.Id, _now)]));
            Assert.That(result.Value.Status, Is.EqualTo(OutputContractStatus.ClosedShort));
            Assert.That(result.Value.ClosureReason, Is.EqualTo(Reason));
            Assert.That(result.Value.ClosedAt, Is.EqualTo(_now));
            Assert.That(result.Value.FinalAttachmentIds, Is.EqualTo([primary]));
            Assert.That(_history.Histories.Select(h => h.EntityType), Is.EquivalentTo(_closeShortHistoryTypes));
            Assert.That(_history.Histories.All(h => h.ChangedBy == _actor.Id && h.ClientIp == "198.51.100.7"), Is.True);
        });
    }

    [Test]
    public async Task CloseShortHandler_WithoutDocuments_DoesNotClaim()
    {
        var result = await CloseShortHandler().Handle(CloseShort() with
        {
            FinalUploadIds = [], PrimaryFinalUploadId = null, UploadRowVersions = new Dictionary<string, string>()
        }, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_claims.Calls, Is.Zero);
            Assert.That(_contract.PrimaryFinalAttachmentId, Is.Null);
            Assert.That(result.Value.FinalAttachmentIds, Is.Empty);
        });
    }

    [Test]
    public async Task CloseShortHandler_PendingLot_ReturnsDomainErrorWithoutSideEffects()
    {
        _reads.State = _reads.State with { HasPendingLots = true };

        var result = await CloseShortHandler().Handle(CloseShort(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(OutputContractErrors.DeliveryLotAwaitingInspection));
            Assert.That(_contract.Status, Is.EqualTo(OutputContractStatus.Open));
            Assert.That(_published.Status, Is.EqualTo(SupplyRequestStatus.Published));
            Assert.That(_supplementary.Status, Is.EqualTo(SupplementaryRequestStatus.Open));
            Assert.That(_store.StagedFor, Is.Empty);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [TestCase("missing")]
    [TestCase("completed")]
    [TestCase("cancelled")]
    [TestCase("stale")]
    public async Task Handlers_ScopeStateOrVersionFailure_HaveNoSideEffects(string variant)
    {
        if (variant == "missing")
        {
            _repository.Contract = null;
        }
        else if (variant == "completed")
        {
            var accepted = new Dictionary<Guid, decimal> { [_first.Id] = 100m, [_second.Id] = 50m };
            Assert.That(_contract.Complete(_todayVietnam, "ref", accepted, accepted, false, Guid.NewGuid(), _now).IsSuccess, Is.True);
        }
        else if (variant == "cancelled")
        {
            Assert.That(_contract.Cancel(Reason, false, _now).IsSuccess, Is.True);
        }

        var stale = new byte[] { 9, 9, 9, 9, 9, 9, 9, 9 };
        var closeShort = await CloseShortHandler().Handle(variant == "stale" ? CloseShort() with { RowVersion = stale } : CloseShort(),
            CancellationToken.None);
        var cancel = await CancelHandler().Handle(variant == "stale" ? Cancel() with { RowVersion = stale } : Cancel(), CancellationToken.None);

        Error expected = variant switch
        {
            "missing" => OutputContractErrors.NotFound(_contract.Id),
            "completed" => OutputContractErrors.ContractAlreadyCompleted,
            "cancelled" => OutputContractErrors.ContractNotOpen,
            _ => CommonErrors.ConcurrencyConflict
        };
        Assert.Multiple(() =>
        {
            Assert.That(closeShort.Error, Is.EqualTo(expected));
            Assert.That(cancel.Error, Is.EqualTo(expected));
            Assert.That(_claims.Calls, Is.Zero);
            Assert.That(_store.StagedFor, Is.Empty);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task CancelHandler_WithoutLots_CancelsAndClosesRequests()
    {
        _reads.State = _reads.State with { HasDeliveryLots = false };

        var result = await CancelHandler().Handle(Cancel(), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_contract.Status, Is.EqualTo(OutputContractStatus.Cancelled));
            Assert.That(_draft.Status, Is.EqualTo(SupplyRequestStatus.Closed));
            Assert.That(_published.Status, Is.EqualTo(SupplyRequestStatus.Closed));
            Assert.That(_supplementary.Status, Is.EqualTo(SupplementaryRequestStatus.Closed));
            Assert.That(_store.StagedFor, Has.Count.EqualTo(1));
            Assert.That(result.Value.Status, Is.EqualTo(OutputContractStatus.Cancelled));
            Assert.That(_history.Histories.Count(h => h.EntityType == "OutputContract"), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task CancelHandler_WithLots_ReturnsConflictWithoutSideEffects()
    {
        var result = await CancelHandler().Handle(Cancel(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(OutputContractErrors.ContractHasDeliveryLots));
            Assert.That(_contract.Status, Is.EqualTo(OutputContractStatus.Open));
            Assert.That(_published.Status, Is.EqualTo(SupplyRequestStatus.Published));
            Assert.That(_store.StagedFor, Is.Empty);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Repository : IOutputContractRepository
    {
        public OutputContract? Contract { get; set; }
        public Task AddAsync(OutputContract contract, CancellationToken ct = default) => throw new InvalidOperationException("Closure must not add.");
        public Task<OutputContract?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Contract?.Id == id ? Contract : null);
        public Task<OutputContract?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Contract?.Id == id ? Contract : null);
    }

    private sealed class Reads : IOutputContractQueries
    {
        public OutputContractCompletionState State { get; set; } = null!;
        public Task<OutputContractDetailResponse?> GetDetailAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<OutputContractReferences> GetReferencesAsync(IReadOnlyList<Guid> fruitIds, IReadOnlyList<Guid> unitIds, IReadOnlyList<Guid> varietyIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<OutputContractCompletionState> GetCompletionStateAsync(Guid contractId, CancellationToken ct) => Task.FromResult(State);
        public Task<bool> ContractExistsAsync(Guid contractId, CancellationToken ct) => throw new NotSupportedException();
        public Task<PaginatedList<ContractAmendmentResponse>> GetAmendmentsPagedAsync(Guid contractId, int pageNumber, int pageSize, CancellationToken ct) => throw new NotSupportedException();
        public Task<PaginatedList<AttachmentMetadataResponse>> GetAttachmentsPagedAsync(Guid contractId, int pageNumber, int pageSize, CancellationToken ct) => throw new NotSupportedException();
        public Task<ContractAttachmentFile?> FindAttachmentFileAsync(Guid contractId, Guid attachmentId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class ClosureStore : IOutputContractClosureStore
    {
        public List<SupplementaryRequest> Open { get; } = [];
        public List<(Guid ContractId, Guid ActorId, DateTimeOffset OccurredAt)> StagedFor { get; } = [];

        public Task<IReadOnlyList<SupplementaryRequest>> GetOpenSupplementaryRequestsAsync(Guid contractId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<SupplementaryRequest>>(Open.ToArray());

        public Task StageContractEndedRecipientsAsync(Guid contractId, Guid actorId, DateTimeOffset occurredAt, CancellationToken ct)
        {
            StagedFor.Add((contractId, actorId, occurredAt));
            return Task.CompletedTask;
        }
    }

    private sealed class Claims : IContractUploadClaims
    {
        public int Calls { get; private set; }
        public ContractDocumentPurpose? LastPurpose { get; private set; }
        public List<ClaimedContractUpload> Claimed { get; } = [];

        public Task<Result<IReadOnlyList<ClaimedContractUpload>>> StageClaimsAsync(Guid contractId, ContractDocumentPurpose purpose,
            IReadOnlyList<Guid> uploadIds, IReadOnlyDictionary<string, string> rowVersions, CancellationToken ct)
        {
            Calls++;
            LastPurpose = purpose;
            Claimed.AddRange(uploadIds.Select(id => new ClaimedContractUpload(id, Guid.NewGuid())));
            return Task.FromResult(Result.Success<IReadOnlyList<ClaimedContractUpload>>(Claimed.ToArray()));
        }
    }
}
