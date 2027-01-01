using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts.Queries.GetOutputContracts;
using HQSCare.Application.Features.OutputContracts;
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
public sealed class CompleteOutputContractCommandTests
{
    // 2026-11-26 03:00 UTC is 10:00 on 2026-11-26 in Vietnam.
    private static readonly DateTimeOffset _now = new(2026, 11, 26, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly _todayVietnam = new(2026, 11, 26);
    private static readonly byte[] _version = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly Guid _uploadA = Guid.NewGuid();
    private static readonly Guid _uploadB = Guid.NewGuid();
    private static readonly string[] _historyTypes = ["OutputContract"];

    private OutputContract _contract = null!;
    private ContractItem _first = null!;
    private ContractItem _second = null!;
    private Repository _repository = null!;
    private Reads _reads = null!;
    private Claims _claims = null!;
    private ClosureStore _store = null!;
    private FakeChangeHistoryRepository _history = null!;
    private FakeCurrentUser _actor = null!;

    [SetUp]
    public void SetUp()
    {
        _contract = OutputContract.Create("UC031-UNIT", "Private Buyer", _todayVietnam.AddDays(-10), _todayVietnam.AddMonths(1)).Value;
        _first = _contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade A", 100m, 10m, _todayVietnam.AddDays(5)).Value;
        _second = _contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade B", 50m, 10m, _todayVietnam.AddDays(5)).Value;
        _first.RecordShipment(100m);
        _second.RecordShipment(55m);
        typeof(OutputContract).GetProperty(nameof(OutputContract.RowVersion))!.SetValue(_contract, _version);
        _repository = new Repository { Contract = _contract };
        _reads = new Reads { State = new(new Dictionary<Guid, decimal> { [_first.Id] = 100m, [_second.Id] = 60m }, false) };
        _claims = new Claims();
        _store = new ClosureStore();
        _history = new FakeChangeHistoryRepository();
        _actor = new FakeCurrentUser(Guid.NewGuid());
    }

    private CompleteOutputContractCommand Command() => new(_contract.Id, _version, _todayVietnam,
        [_uploadA, _uploadB], _uploadB,
        new Dictionary<string, string> { [_uploadA.ToString("D")] = "AAAAAAAAB9E=", [_uploadB.ToString("D")] = "AAAAAAAAB9I=" });

    private static CompleteOutputContractCommandValidator Validator() => new(new FixedTime(_now));

    private CompleteOutputContractCommandHandler Handler() => new(_repository, _reads, _claims, _store, _history, _actor,
        new FakeClientIpProvider("198.51.100.7"), new FixedTime(_now));

    [Test]
    public void Validator_ValidCommand_HasNoErrors()
        => Validator().TestValidate(Command()).ShouldNotHaveAnyValidationErrors();

    [Test]
    public void Validator_MissingRequiredParts_UsesRequiredCodes()
    {
        var result = Validator().TestValidate(Command() with
        {
            RowVersion = [], HandoverDate = null, FinalUploadIds = [], PrimaryFinalUploadId = null,
            UploadRowVersions = new Dictionary<string, string>()
        });

        result.ShouldHaveValidationErrorFor(x => x.RowVersion).WithErrorCode(OutputContractValidationCodes.RowVersionRequired);
        result.ShouldHaveValidationErrorFor(x => x.HandoverDate).WithErrorCode(OutputContractValidationCodes.HandoverDateRequired);
        result.ShouldHaveValidationErrorFor(x => x.FinalUploadIds).WithErrorCode(OutputContractValidationCodes.FinalUploadIdsRequired);
    }

    [TestCase(0, false)]
    [TestCase(1, true)]
    [TestCase(-30, false)]
    public void Validator_HandoverDate_RejectsOnlyFutureVietnamDays(int offsetDays, bool rejected)
    {
        var result = Validator().TestValidate(Command() with { HandoverDate = _todayVietnam.AddDays(offsetDays) });

        if (rejected)
        {
            result.ShouldHaveValidationErrorFor(x => x.HandoverDate).WithErrorCode(OutputContractValidationCodes.HandoverDateInFuture);
        }
        else
        {
            result.ShouldNotHaveValidationErrorFor(x => x.HandoverDate);
        }
    }

    [Test]
    public void Validator_InvalidUploadSet_UsesUploadCodes()
    {
        Validator().TestValidate(Command() with { FinalUploadIds = [_uploadA, _uploadA] })
            .ShouldHaveValidationErrorFor(x => x.FinalUploadIds).WithErrorCode(OutputContractValidationCodes.FinalUploadIdsInvalidValue);
        Validator().TestValidate(Command() with { FinalUploadIds = [Guid.Empty] })
            .ShouldHaveValidationErrorFor(x => x.FinalUploadIds).WithErrorCode(OutputContractValidationCodes.FinalUploadIdsInvalidValue);
        Validator().TestValidate(Command() with { PrimaryFinalUploadId = Guid.NewGuid() })
            .ShouldHaveValidationErrorFor(x => x.PrimaryFinalUploadId).WithErrorCode(OutputContractValidationCodes.PrimaryFinalUploadIdNotInFinalUploads);
        Validator().TestValidate(Command() with { PrimaryFinalUploadId = null })
            .ShouldHaveValidationErrorFor(x => x.PrimaryFinalUploadId).WithErrorCode(OutputContractValidationCodes.PrimaryFinalUploadIdNotInFinalUploads);
        Validator().TestValidate(Command() with { UploadRowVersions = new Dictionary<string, string> { [_uploadA.ToString("D")] = "AAAAAAAAB9E=" } })
            .ShouldHaveValidationErrorFor(x => x.UploadRowVersions).WithErrorCode(OutputContractValidationCodes.UploadRowVersionsInvalidValue);
    }

    [TestCase("missing")]
    [TestCase("completed")]
    [TestCase("stale")]
    public async Task Handler_ScopeStateOrVersionFailure_DoesNotClaim(string variant)
    {
        if (variant == "missing")
        {
            _repository.Contract = null;
        }
        else if (variant == "completed")
        {
            Assert.That(_contract.Complete(_todayVietnam, "ref", false, Guid.NewGuid(), _now).IsSuccess, Is.True);
        }

        var result = await Handler().Handle(variant == "stale" ? Command() with { RowVersion = [9, 9, 9, 9, 9, 9, 9, 9] } : Command(), CancellationToken.None);

        Error expected = variant switch
        {
            "missing" => OutputContractErrors.NotFound(_contract.Id),
            "completed" => OutputContractErrors.ContractAlreadyCompleted,
            _ => CommonErrors.ConcurrencyConflict
        };
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(expected));
            Assert.That(_claims.Calls, Is.Zero);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handler_ClaimFails_ReturnsClaimErrorWithoutCompleting()
    {
        _claims.Failure = AttachmentErrors.UploadConflict;

        var result = await Handler().Handle(Command(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(AttachmentErrors.UploadConflict));
            Assert.That(_contract.Status, Is.EqualTo(OutputContractStatus.Open));
            Assert.That(_reads.Calls, Is.Zero);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handler_DomainConditionFails_ReturnsDomainError()
    {
        _reads.State = new(_reads.State.AcceptedByItem, true);

        var result = await Handler().Handle(Command(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(OutputContractErrors.ContractCompletionConditionsNotMet));
            Assert.That(_contract.Status, Is.EqualTo(OutputContractStatus.Open));
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handler_Valid_CompletesWithClaimedPrimaryAuditAndDetail()
    {
        var result = await Handler().Handle(Command(), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var primary = _claims.Claimed.Single(c => c.UploadId == _uploadB).AttachmentId;
        Assert.Multiple(() =>
        {
            Assert.That(_claims.Calls, Is.EqualTo(1));
            Assert.That(_claims.LastPurpose, Is.EqualTo(ContractDocumentPurpose.FinalDeliveryReceipt));
            Assert.That(_reads.Calls, Is.EqualTo(1));
            Assert.That(_contract.Status, Is.EqualTo(OutputContractStatus.Completed));
            Assert.That(_contract.CompletedAt, Is.EqualTo(_now));
            Assert.That(_contract.PrimaryFinalAttachmentId, Is.EqualTo(primary));
            Assert.That(_contract.FinalHandoverDocumentRef, Is.EqualTo(primary.ToString("D")));
            Assert.That(_second.QuantityDeliveredToBuyer, Is.EqualTo(55m));
            // B1: completion ends open requests and tells the orchards, like closing short does.
            Assert.That(_store.StagedFor, Is.EqualTo([(_contract.Id, _actor.Id, _now)]));
            Assert.That(result.Value.Status, Is.EqualTo(OutputContractStatus.Completed));
            Assert.That(result.Value.CompletedAt, Is.EqualTo(_now));
            Assert.That(result.Value.PrimaryAttachmentId, Is.EqualTo(primary));
            Assert.That(result.Value.FinalAttachmentIds, Is.EquivalentTo(_claims.Claimed.Select(c => c.AttachmentId)));
            Assert.That(result.Value.Items.Single(i => i.Id == _second.Id).QuantityDeliveredToBuyer, Is.EqualTo(55m));
            Assert.That(_history.Histories.Select(h => h.EntityType), Is.EquivalentTo(_historyTypes));
            Assert.That(_history.Histories.All(h => h.ChangedBy == _actor.Id && h.ClientIp == "198.51.100.7"), Is.True);
        });
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Repository : IOutputContractRepository
    {
        public OutputContract? Contract { get; set; }
        public Task AddAsync(OutputContract contract, CancellationToken ct = default) => throw new InvalidOperationException("Completion must not add.");
        public Task<OutputContract?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Contract?.Id == id ? Contract : null);
        public Task<OutputContract?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Contract?.Id == id ? Contract : null);
    }

    private sealed class Reads : IOutputContractQueries
    {
        public Task<PaginatedList<OutputContractSummaryResponse>> GetPagedAsync(GetOutputContractsQuery query, CancellationToken ct) => throw new NotSupportedException();
        public OutputContractCompletionState State { get; set; } = null!;
        public int Calls { get; private set; }
        public Task<OutputContractDetailResponse?> GetDetailAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<OutputContractReferences> GetReferencesAsync(IReadOnlyList<Guid> fruitIds, IReadOnlyList<Guid> unitIds, IReadOnlyList<Guid> varietyIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<OutputContractCompletionState> GetCompletionStateAsync(Guid contractId, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(State);
        }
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

        public List<CommitmentAdjustmentRequest> PendingAdjustments { get; } = [];

        public Task<IReadOnlyList<CommitmentAdjustmentRequest>> GetPendingAdjustmentsAsync(Guid contractId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<CommitmentAdjustmentRequest>>(PendingAdjustments);

        public Task StageContractEndedRecipientsAsync(Guid contractId, Guid actorId, DateTimeOffset occurredAt, CancellationToken ct)
        {
            StagedFor.Add((contractId, actorId, occurredAt));
            return Task.CompletedTask;
        }
    }

    private sealed class Claims : IContractUploadClaims
    {
        public Error? Failure { get; set; }
        public int Calls { get; private set; }
        public ContractDocumentPurpose? LastPurpose { get; private set; }
        public List<ClaimedContractUpload> Claimed { get; } = [];

        public Task<Result<IReadOnlyList<ClaimedContractUpload>>> StageClaimsAsync(Guid contractId, ContractDocumentPurpose purpose,
            IReadOnlyList<Guid> uploadIds, IReadOnlyDictionary<string, string> rowVersions, CancellationToken ct,
            AttachmentOwner? owner = null)
        {
            Calls++;
            LastPurpose = purpose;
            if (Failure is not null)
            {
                return Task.FromResult(Result.Failure<IReadOnlyList<ClaimedContractUpload>>(Failure));
            }

            Claimed.AddRange(uploadIds.Select(id => new ClaimedContractUpload(id, Guid.NewGuid())));
            return Task.FromResult(Result.Success<IReadOnlyList<ClaimedContractUpload>>(Claimed.ToArray()));
        }
    }
}
