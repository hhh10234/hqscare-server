using HQSCare.Application.Features.Commitments;
using HQSCare.Application.Features.Commitments.Commands.ReconfirmCommitment;
using HQSCare.Application.Features.Commitments.Commands.SubmitCommitments;
using HQSCare.Application.Features.Commitments.Commands.ReviseCommitment;
using HQSCare.Application.Features.Commitments.Commands.WithdrawCommitment;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using NUnit.Framework;
using HQSCare.Application.Features.Commitments.Common;

namespace HQSCare.Application.UnitTests.Features.Commitments;

[TestFixture]
public class CommitmentHandlerTests
{
    private sealed class Store : ICommitmentMutationContext, IOutputCommitmentRepository, IOutputContractRepository
    {
        public Guid? LockedContractId { get; private set; }
        public OutputContract Contract { get; } = OutputContract.Create("HANDLER", "Buyer", new DateOnly(2026, 11, 17), new DateOnly(2026, 12, 1)).Value;
        public OutputCommitment? Commitment { get; set; }
        public IReadOnlyList<SupplyRequestItem> Items { get; set; } = [];
        public List<OutputCommitment> Added { get; } = [];
        public void PinLockedContract(Guid contractId) => LockedContractId = contractId;
        public Task<Result<Guid>> ResolveContractAsync(Guid orchardId, IReadOnlyList<Guid> itemIds, Guid actorId, CancellationToken ct) => Task.FromResult(Result.Success(Contract.Id));
        public Task<Guid?> ResolveSupplyItemAsync(Guid orchardId, Guid commitmentId, Guid actorId, CancellationToken ct) => Task.FromResult<Guid?>(Commitment?.SupplyRequestItemId);
        public Task<IReadOnlyList<SupplyRequestItem>> LoadItemsAsync(IReadOnlyList<Guid> ids, CancellationToken ct) => Task.FromResult(Items);
        public Task AddRangeAsync(IReadOnlyList<OutputCommitment> commitments, CancellationToken ct) { Added.AddRange(commitments); return Task.CompletedTask; }
        public Task<CommitmentAdjustmentRequest?> GetPendingAdjustmentAsync(Guid commitmentId, CancellationToken ct) => Task.FromResult<CommitmentAdjustmentRequest?>(null);
        public Task<OutputCommitment?> GetByIdAsync(Guid orchardId, Guid id, CancellationToken ct) => Task.FromResult(Commitment);
        public Task<OutputContract?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult<OutputContract?>(Contract);
        public Task<OutputContract?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult<OutputContract?>(Contract);
        public Task AddAsync(OutputContract contract, CancellationToken ct = default) => Task.CompletedTask;
        public CommitmentAllocationInfo? Allocation { get; set; }
        public bool HasLots { get; set; }
        public Task<bool> HasActiveLotsAsync(Guid orchardId, Guid supplyRequestItemId, CancellationToken ct) => Task.FromResult(HasLots);
        public ContractAllocation? TrackedAllocation { get; set; }
        public Task<ContractAllocation?> GetTrackedAllocationAsync(Guid orchardId, Guid supplyRequestItemId, CancellationToken ct) => Task.FromResult(TrackedAllocation);
        public bool AboveYield { get; set; }
        public Task<bool> ExceedsExpectedYieldAsync(Guid orchardId, Guid supplyRequestItemId, decimal quantity, Guid? excludedCommitmentId, CancellationToken ct) => Task.FromResult(AboveYield);
        public List<string> Staged { get; } = [];
        public Task<CommitmentAllocationInfo?> GetAllocationAsync(Guid orchardId, Guid supplyRequestItemId, CancellationToken ct) => Task.FromResult(Allocation);
        public Task StageCommitmentChangedAsync(Guid commitmentId, Guid actorId, DateTimeOffset occurredAt, string message, CancellationToken ct)
        {
            Staged.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 11, 17, 8, 0, 0, TimeSpan.Zero);
    }

    // Three days after the response deadline used by the reconfirmation tests.
    private sealed class LateClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);
    }

    // A published item at terms version 1 (Grade A, 12 000) with a commitment of 10 that accepted it; bumpTerms moves the item to
    // version 2 by changing the criteria (GBR-131).
    private static (Store Store, OrchardSupplyRequest Request, SupplyRequestItem Item) SeedAccepted(bool bumpTerms)
    {
        var store = new Store();
        store.PinLockedContract(store.Contract.Id);
        var day = new DateOnly(2026, 11, 17);
        var request = OrchardSupplyRequest.Create(store.Contract.Id, "TERMS").Value;
        var item = request.AddItem(Guid.NewGuid(), 100m, "Grade A", day, day.AddDays(5), 12_000m).Value;
        request.Publish(day);
        typeof(SupplyRequestItem).GetProperty(nameof(SupplyRequestItem.OrchardSupplyRequest))!.SetValue(item, request);
        store.Items = [item];
        store.Commitment = OutputCommitment.Create(Guid.NewGuid(), item.Id, 10m, day, new FixedClock().GetUtcNow(), day,
            terms: item.CurrentCommitmentTerms).Value;
        typeof(OutputCommitment).GetProperty(nameof(OutputCommitment.SupplyRequestItem))!.SetValue(store.Commitment, item);
        if (bumpTerms)
        {
            Assert.That(request.ApplyChanges([new SupplyRequestItemChange(item.Id, null, null, "Grade B", null)], day).IsSuccess, Is.True);
        }
        return (store, request, item);
    }

    private sealed class InstantClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // GBR-23, GBR-105: the response deadline ends with the day in Vietnam, not in UTC.
    [TestCase("2026-11-18T16:59:59+00:00", true)]
    [TestCase("2026-11-18T17:00:00+00:00", false)]
    public async Task Revise_FollowsTheVietnamDayOfTheDeadline(string instant, bool accepted)
    {
        var clock = new InstantClock(DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture));
        var store = new Store();
        store.PinLockedContract(store.Contract.Id);
        var signed = new DateOnly(2026, 11, 17);
        var request = OrchardSupplyRequest.Create(store.Contract.Id, "PUBLISHED").Value;
        var item = request.AddItem(Guid.NewGuid(), 100m, "Grade A", signed.AddDays(1), signed.AddDays(5)).Value;
        store.Commitment = OutputCommitment.Create(Guid.NewGuid(), item.Id, 10m, signed, new FixedClock().GetUtcNow(), signed.AddDays(1)).Value;
        typeof(OutputCommitment).GetProperty(nameof(OutputCommitment.SupplyRequestItem))!.SetValue(store.Commitment, item);
        var actor = new FakeCurrentUser(Guid.NewGuid());

        var result = await new ReviseCommitmentCommandHandler(new CommitmentMutationGuard(store, store, store, actor), new FakeChangeHistoryRepository(), actor,
            new FakeClientIpProvider("198.51.100.42"), clock).Handle(new ReviseCommitmentCommand(store.Commitment.MemberOrchardId, store.Commitment.Id, 30m, "Updated", "Reason",
                store.Commitment.RowVersion), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.EqualTo(accepted), result.Error?.Code);
        Assert.That(store.Commitment.CommittedQuantity, Is.EqualTo(accepted ? 30m : 10m));
    }

    private static ReconfirmCommitmentCommandHandler Reconfirmer(Store store, FakeChangeHistoryRepository history, TimeProvider clock)
    {
        var actor = new FakeCurrentUser(Guid.NewGuid());
        return new ReconfirmCommitmentCommandHandler(new CommitmentMutationGuard(store, store, store, actor), history, actor,
            new FakeClientIpProvider("198.51.100.42"), clock);
    }

    [Test]
    public async Task Reconfirm_AwaitingCommitment_AcceptsCurrentTermsWithUpdateHistory()
    {
        var (store, _, item) = SeedAccepted(bumpTerms: true);
        var history = new FakeChangeHistoryRepository();
        var result = await Reconfirmer(store, history, new FixedClock()).Handle(new ReconfirmCommitmentCommand(store.Commitment!.MemberOrchardId,
            store.Commitment.Id, 2, null, store.Commitment.RowVersion), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        var entry = history.Histories.Single();
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.AcceptedTermsVersion, Is.EqualTo(2));
            Assert.That(store.Commitment.NeedsReconfirmation(item.TermsVersion), Is.False);
            Assert.That(store.Commitment.AcceptedQualityCriteria, Is.EqualTo("Grade B"));
            Assert.That(entry.Action, Is.EqualTo("Update"));
            Assert.That(entry.ChangedFields, Is.EqualTo("AcceptedTermsVersion,AcceptedQualityCriteria,AcceptedMemberPurchasePrice,AcceptedServiceFeePerUnit"));
            Assert.That(entry.OldValues, Does.Contain("\"AcceptedTermsVersion\":1").And.Contain("Grade A"));
            Assert.That(entry.NewValues, Does.Contain("\"AcceptedTermsVersion\":2").And.Contain("Grade B"));
            Assert.That(store.Staged, Is.Empty);
        });
    }

    [Test]
    public async Task Reconfirm_LowerQuantityWithAllocation_StagesRevisedNotice()
    {
        var (store, _, _) = SeedAccepted(bumpTerms: true);
        store.Allocation = new CommitmentAllocationInfo("Orchard A", 8m);
        var history = new FakeChangeHistoryRepository();
        var result = await Reconfirmer(store, history, new FixedClock()).Handle(new ReconfirmCommitmentCommand(store.Commitment!.MemberOrchardId,
            store.Commitment.Id, 2, 6m, store.Commitment.RowVersion), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(store.Commitment.CommittedQuantity, Is.EqualTo(6m));
            Assert.That(history.Histories.Single().ChangedFields, Does.EndWith(",CommittedQuantity,CommitmentDate,CommittedAt"));
            Assert.That(store.Staged.Single(), Is.EqualTo("Orchard Orchard A has revised its commitment from 10 to 6 while holding an allocation of 8."));
        });
    }

    // F4: a Closed request still lets an orchard accept the new terms; a commitment already on the current terms is refused there.
    [TestCase(true, null)]
    [TestCase(false, "OutputCommitment.SupplyRequestClosed")]
    public async Task Reconfirm_ClosedRequest_AllowedOnlyWhileAwaiting(bool awaiting, string? code)
    {
        var (store, request, item) = SeedAccepted(bumpTerms: awaiting);
        request.ClosePublished("Enough supply", new FixedClock().GetUtcNow());
        var result = await Reconfirmer(store, new FakeChangeHistoryRepository(), new FixedClock()).Handle(new ReconfirmCommitmentCommand(
            store.Commitment!.MemberOrchardId, store.Commitment.Id, item.TermsVersion, null, store.Commitment.RowVersion), CancellationToken.None);
        Assert.That(result.IsSuccess ? null : result.Error.Code, Is.EqualTo(code));
    }

    [TestCase(1, "OutputCommitment.TermsChanged")]
    [TestCase(2, null)]
    public async Task Reconfirm_PresentedVersion_MustBeCurrent(int presented, string? code)
    {
        var (store, _, _) = SeedAccepted(bumpTerms: true);
        var result = await Reconfirmer(store, new FakeChangeHistoryRepository(), new FixedClock()).Handle(new ReconfirmCommitmentCommand(
            store.Commitment!.MemberOrchardId, store.Commitment.Id, presented, null, store.Commitment.RowVersion), CancellationToken.None);
        Assert.That(result.IsSuccess ? null : result.Error.Code, Is.EqualTo(code));
    }

    // D3: past the deadline an orchard awaiting reconfirmation may still withdraw, unless it has already delivered.
    [TestCase(true, false, null)]
    [TestCase(true, true, "OutputCommitment.ResponseDeadlineExpired")]
    [TestCase(false, false, "OutputCommitment.ResponseDeadlineExpired")]
    public async Task Withdraw_AfterDeadline_AllowedWhileAwaitingWithoutLots(bool awaiting, bool hasLots, string? code)
    {
        var (store, _, _) = SeedAccepted(bumpTerms: awaiting);
        store.HasLots = hasLots;
        var actor = new FakeCurrentUser(Guid.NewGuid());
        var result = await new WithdrawCommitmentCommandHandler(new CommitmentMutationGuard(store, store, store, actor), store, new FakeChangeHistoryRepository(),
            actor, new FakeClientIpProvider("198.51.100.42"), new LateClock()).Handle(new WithdrawCommitmentCommand(store.Commitment!.MemberOrchardId,
            store.Commitment.Id, null, store.Commitment.RowVersion), CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess ? null : result.Error.Code, Is.EqualTo(code));
            Assert.That(store.Commitment.DeletedAt.HasValue, Is.EqualTo(code is null));
        });
    }

    [Test]
    public async Task Submit_StaleTermsVersion_RejectsWholeBatch()
    {
        var (store, _, item) = SeedAccepted(bumpTerms: true);
        var history = new FakeChangeHistoryRepository();
        var result = await new SubmitCommitmentsCommandHandler(store, store, store, history, new FakeCurrentUser(Guid.NewGuid()),
            new FakeClientIpProvider("198.51.100.42"), new FixedClock()).Handle(
                new SubmitCommitmentsCommand(Guid.NewGuid(), [new SubmitCommitmentItem(item.Id, 10m, null, 1)]), CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo("OutputCommitment.TermsChanged"));
            Assert.That(store.Added, Is.Empty);
            Assert.That(history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Revise_AwaitingCommitment_AcceptsCurrentTerms()
    {
        var (store, _, _) = SeedAccepted(bumpTerms: true);
        var history = new FakeChangeHistoryRepository();
        var actor = new FakeCurrentUser(Guid.NewGuid());
        var result = await new ReviseCommitmentCommandHandler(new CommitmentMutationGuard(store, store, store, actor), history, actor,
            new FakeClientIpProvider("198.51.100.42"), new FixedClock()).Handle(new ReviseCommitmentCommand(store.Commitment!.MemberOrchardId,
            store.Commitment.Id, 12m, null, null, store.Commitment.RowVersion, 2), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.AcceptedTermsVersion, Is.EqualTo(2));
            Assert.That(history.Histories.Single().ChangedFields, Does.EndWith(",AcceptedTermsVersion"));
        });
    }

    [Test]
    public async Task Submit_ValidPublishedBatch_StagesAllCommitmentsAndTrustedAudit()
    {
        var store = new Store();
        store.PinLockedContract(store.Contract.Id);
        var day = new DateOnly(2026, 11, 17);
        var request = OrchardSupplyRequest.Create(store.Contract.Id, "PUBLISHED").Value;
        var first = request.AddItem(Guid.NewGuid(), 100m, "Grade A", day, day.AddDays(1)).Value;
        var second = request.AddItem(Guid.NewGuid(), 100m, "Grade B", day, day.AddDays(1)).Value;
        request.Publish(day);
        typeof(SupplyRequestItem).GetProperty(nameof(SupplyRequestItem.OrchardSupplyRequest))!.SetValue(first, request);
        typeof(SupplyRequestItem).GetProperty(nameof(SupplyRequestItem.OrchardSupplyRequest))!.SetValue(second, request);
        store.Items = [first, second];
        var history = new FakeChangeHistoryRepository();
        var actor = new FakeCurrentUser(Guid.NewGuid());
        var result = await new SubmitCommitmentsCommandHandler(store, store, store, history, actor,
            new FakeClientIpProvider("198.51.100.42"), new FixedClock()).Handle(
                new SubmitCommitmentsCommand(Guid.NewGuid(), [new SubmitCommitmentItem(first.Id, 10m, "First"),
                    new SubmitCommitmentItem(second.Id, 20m, "Second")]), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(store.Added, Has.Count.EqualTo(2));
            Assert.That(result.Value.Items.Select(i => i.CommittedQuantity), Is.EquivalentTo((decimal[])[10m, 20m]));
            Assert.That(history.Histories, Has.Count.EqualTo(2));
            Assert.That(history.Histories.All(h => h.ChangedBy == actor.Id && h.ClientIp == "198.51.100.42"), Is.True);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ReviseOrWithdraw_ValidCurrentToken_StagesTrustedAudit(bool withdraw)
    {
        var store = new Store();
        store.PinLockedContract(store.Contract.Id);
        var day = new DateOnly(2026, 11, 17);
        var request = OrchardSupplyRequest.Create(store.Contract.Id, "PUBLISHED").Value;
        var item = request.AddItem(Guid.NewGuid(), 100m, "Grade A", day, day.AddDays(1)).Value;
        store.Commitment = OutputCommitment.Create(Guid.NewGuid(), item.Id, 10m, day,
            new FixedClock().GetUtcNow(), day).Value;
        typeof(OutputCommitment).GetProperty(nameof(OutputCommitment.SupplyRequestItem))!.SetValue(store.Commitment, item);
        var history = new FakeChangeHistoryRepository();
        var actor = new FakeCurrentUser(Guid.NewGuid());
        var ip = new FakeClientIpProvider("198.51.100.42");
        var guard = new CommitmentMutationGuard(store, store, store, actor);
        var result = withdraw
            ? await new WithdrawCommitmentCommandHandler(guard, store, history, actor, ip, new FixedClock()).Handle(
                new WithdrawCommitmentCommand(store.Commitment.MemberOrchardId, store.Commitment.Id, "Reason", store.Commitment.RowVersion), CancellationToken.None)
            : await new ReviseCommitmentCommandHandler(guard, history, actor, ip, new FixedClock()).Handle(
                new ReviseCommitmentCommand(store.Commitment.MemberOrchardId, store.Commitment.Id, 30m, "Updated", "Reason", store.Commitment.RowVersion), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(history.Histories.Single().ChangedBy, Is.EqualTo(actor.Id));
            Assert.That(history.Histories.Single().Reason, Is.EqualTo("Reason"));
            Assert.That(history.Histories.Single().Action, Is.EqualTo(withdraw ? "Delete" : "Update"));
            Assert.That(store.Commitment.CommittedQuantity, Is.EqualTo(withdraw ? 10m : 30m));
            Assert.That(store.Commitment.DeletedAt.HasValue, Is.EqualTo(withdraw));
        });
    }

    [Test]
    public async Task Submit_PostLockParentMismatch_RejectsWithoutStaging()
    {
        var store = new Store();
        store.PinLockedContract(Guid.NewGuid());
        var history = new FakeChangeHistoryRepository();
        var actor = new FakeCurrentUser(Guid.NewGuid());
        var result = await new SubmitCommitmentsCommandHandler(store, store, store, history, actor,
            new FakeClientIpProvider("198.51.100.42"), TimeProvider.System).Handle(
                new SubmitCommitmentsCommand(Guid.NewGuid(), [new SubmitCommitmentItem(Guid.NewGuid(), 10m, null)]), CancellationToken.None);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("Common.ConcurrencyConflict"));
        Assert.That(store.Added, Is.Empty);
        Assert.That(history.Histories, Is.Empty);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ReviseOrWithdraw_StaleToken_DoesNotMutateOrAudit(bool withdraw)
    {
        var store = new Store();
        store.PinLockedContract(store.Contract.Id);
        var day = new DateOnly(2026, 11, 17);
        store.Commitment = OutputCommitment.Create(Guid.NewGuid(), Guid.NewGuid(), 10m, day,
            new DateTimeOffset(2026, 11, 17, 8, 0, 0, TimeSpan.Zero), day).Value;
        var history = new FakeChangeHistoryRepository();
        var actor = new FakeCurrentUser(Guid.NewGuid());
        var ip = new FakeClientIpProvider("198.51.100.42");
        var guard = new CommitmentMutationGuard(store, store, store, actor);
        var result = withdraw
            ? await new WithdrawCommitmentCommandHandler(guard, store, history, actor, ip, TimeProvider.System).Handle(
                new WithdrawCommitmentCommand(store.Commitment.MemberOrchardId, store.Commitment.Id, null, new byte[8]), CancellationToken.None)
            : await new ReviseCommitmentCommandHandler(guard, history, actor, ip, TimeProvider.System).Handle(
                new ReviseCommitmentCommand(store.Commitment.MemberOrchardId, store.Commitment.Id, 99m, null, null, new byte[8]), CancellationToken.None);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("Common.ConcurrencyConflict"));
        Assert.That(store.Commitment.CommittedQuantity, Is.EqualTo(10m));
        Assert.That(store.Commitment.DeletedAt, Is.Null);
        Assert.That(history.Histories, Is.Empty);
    }

    // MSG-82: a closed request keeps its commitments but accepts no new, revised or withdrawn ones.
    [TestCase("submit")]
    [TestCase("revise")]
    [TestCase("withdraw")]
    public async Task Commitment_ClosedSupplyRequest_RejectedWithoutStaging(string action)
    {
        var store = new Store();
        store.PinLockedContract(store.Contract.Id);
        var day = new DateOnly(2026, 11, 17);
        var request = OrchardSupplyRequest.Create(store.Contract.Id, "CLOSED").Value;
        var item = request.AddItem(Guid.NewGuid(), 100m, "Grade A", day, day.AddDays(1), 1m).Value;
        request.Publish(day);
        typeof(SupplyRequestItem).GetProperty(nameof(SupplyRequestItem.OrchardSupplyRequest))!.SetValue(item, request);
        store.Items = [item];
        store.Commitment = OutputCommitment.Create(Guid.NewGuid(), item.Id, 10m, day, new FixedClock().GetUtcNow(), day).Value;
        typeof(OutputCommitment).GetProperty(nameof(OutputCommitment.SupplyRequestItem))!.SetValue(store.Commitment, item);
        request.ClosePublished("Enough supply", new FixedClock().GetUtcNow());
        var history = new FakeChangeHistoryRepository();
        var actor = new FakeCurrentUser(Guid.NewGuid());
        var ip = new FakeClientIpProvider("198.51.100.42");
        var guard = new CommitmentMutationGuard(store, store, store, actor);
        var error = action switch
        {
            "submit" => (await new SubmitCommitmentsCommandHandler(store, store, store, history, actor, ip, new FixedClock()).Handle(
                new SubmitCommitmentsCommand(Guid.NewGuid(), [new SubmitCommitmentItem(item.Id, 10m, null)]), CancellationToken.None)).Error,
            "revise" => (await new ReviseCommitmentCommandHandler(guard, history, actor, ip, new FixedClock()).Handle(
                new ReviseCommitmentCommand(store.Commitment.MemberOrchardId, store.Commitment.Id, 30m, null, null, store.Commitment.RowVersion),
                CancellationToken.None)).Error,
            _ => (await new WithdrawCommitmentCommandHandler(guard, store, history, actor, ip, new FixedClock()).Handle(
                new WithdrawCommitmentCommand(store.Commitment.MemberOrchardId, store.Commitment.Id, null, store.Commitment.RowVersion),
                CancellationToken.None)).Error
        };
        Assert.Multiple(() =>
        {
            Assert.That(error.Code, Is.EqualTo("OutputCommitment.SupplyRequestClosed"));
            Assert.That(store.Added, Is.Empty);
            Assert.That(store.Commitment.CommittedQuantity, Is.EqualTo(10m));
            Assert.That(store.Commitment.DeletedAt, Is.Null);
            Assert.That(history.Histories, Is.Empty);
        });
    }

    // FE-02 AMENDMENT-v0.5 §5 (MSG-84): only an orchard that already holds an allocation triggers the cooperative notice.
    [TestCase(false, 0, false)]
    [TestCase(false, 25, true)]
    [TestCase(true, 0, false)]
    [TestCase(true, 25, true)]
    public async Task ReviseOrWithdraw_WithAllocation_StagesCommitmentChanged(bool withdraw, decimal allocated, bool expected)
    {
        var store = new Store();
        store.PinLockedContract(store.Contract.Id);
        var day = new DateOnly(2026, 11, 17);
        var request = OrchardSupplyRequest.Create(store.Contract.Id, "PUBLISHED").Value;
        var item = request.AddItem(Guid.NewGuid(), 100m, "Grade A", day, day.AddDays(1)).Value;
        store.Commitment = OutputCommitment.Create(Guid.NewGuid(), item.Id, 10m, day, new FixedClock().GetUtcNow(), day).Value;
        typeof(OutputCommitment).GetProperty(nameof(OutputCommitment.SupplyRequestItem))!.SetValue(store.Commitment, item);
        store.Allocation = new CommitmentAllocationInfo("Orchard A", allocated);
        var actor = new FakeCurrentUser(Guid.NewGuid());
        var ip = new FakeClientIpProvider("198.51.100.42");
        var guard = new CommitmentMutationGuard(store, store, store, actor);
        var result = withdraw
            ? await new WithdrawCommitmentCommandHandler(guard, store, new FakeChangeHistoryRepository(), actor, ip, new FixedClock()).Handle(
                new WithdrawCommitmentCommand(store.Commitment.MemberOrchardId, store.Commitment.Id, "Crop loss", store.Commitment.RowVersion), CancellationToken.None)
            : await new ReviseCommitmentCommandHandler(guard, new FakeChangeHistoryRepository(), actor, ip, new FixedClock()).Handle(
                new ReviseCommitmentCommand(store.Commitment.MemberOrchardId, store.Commitment.Id, 4m, null, "Crop loss", store.Commitment.RowVersion), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(store.Staged, Has.Count.EqualTo(expected ? 1 : 0));
        if (expected)
        {
            Assert.That(store.Staged[0], Is.EqualTo(withdraw
                ? "Orchard Orchard A has withdrawn its commitment of 10 while holding an allocation of 25. Reason: Crop loss"
                : "Orchard Orchard A has revised its commitment from 10 to 4 while holding an allocation of 25. Reason: Crop loss"));
        }
    }

    // C1 (GBR-132, AMENDMENT-v0.9 §8): changed terms without a delivery let the orchard leave even after accepting its allocation,
    // and the allocation goes to zero with it. With a delivery, or on unchanged terms, it still has to ask for an adjustment.
    [TestCase(true, false, null)]
    [TestCase(true, true, "OutputCommitment.AllocationAccepted")]
    [TestCase(false, false, "OutputCommitment.AllocationAccepted")]
    public async Task Withdraw_WithAcceptedAllocation_OnlyWhenTermsChangedWithoutLots(bool termsChanged, bool hasLots, string? code)
    {
        var (store, _, item) = SeedAccepted(bumpTerms: termsChanged);
        store.HasLots = hasLots;
        store.Allocation = new CommitmentAllocationInfo("Orchard A", 8m, 8m);
        store.TrackedAllocation = ContractAllocation.Create(store.Commitment!.MemberOrchardId, item.Id, 8m, new DateOnly(2026, 11, 17)).Value;
        var history = new FakeChangeHistoryRepository();
        var actor = new FakeCurrentUser(Guid.NewGuid());
        var result = await new WithdrawCommitmentCommandHandler(new CommitmentMutationGuard(store, store, store, actor), store, history, actor,
            new FakeClientIpProvider("198.51.100.42"), new FixedClock()).Handle(new WithdrawCommitmentCommand(store.Commitment.MemberOrchardId,
            store.Commitment.Id, null, store.Commitment.RowVersion), CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess ? null : result.Error.Code, Is.EqualTo(code));
            Assert.That(store.TrackedAllocation.AcceptedQuantity, Is.EqualTo(code is null ? 0m : 8m));
            Assert.That(store.TrackedAllocation.AllocatedQuantity, Is.EqualTo(code is null ? 0m : 8m));
            Assert.That(history.Histories.Count(h => h.EntityType == "ContractAllocation"), Is.EqualTo(code is null ? 1 : 0));
        });
    }

    // MSG-132 (AMENDMENT-v0.9 §6): the warning stops the first attempt only, and only for a new or larger commitment.
    [TestCase("submit", false, "OutputCommitment.AboveExpectedYield")]
    [TestCase("submit", true, null)]
    [TestCase("raise", false, "OutputCommitment.AboveExpectedYield")]
    [TestCase("raise", true, null)]
    [TestCase("lower", false, null)]
    public async Task AboveExpectedYield_WarnsUntilConfirmed(string action, bool confirmed, string? code)
    {
        var (store, _, item) = SeedAccepted(bumpTerms: false);
        store.AboveYield = true;
        var history = new FakeChangeHistoryRepository();
        var actor = new FakeCurrentUser(Guid.NewGuid());
        var ip = new FakeClientIpProvider("198.51.100.42");
        Error? error;
        if (action == "submit")
        {
            var submitted = await new SubmitCommitmentsCommandHandler(store, store, store, history, actor, ip, new FixedClock()).Handle(
                new SubmitCommitmentsCommand(Guid.NewGuid(), [new SubmitCommitmentItem(item.Id, 10m, null)], confirmed), CancellationToken.None);
            error = submitted.IsSuccess ? null : submitted.Error;
        }
        else
        {
            var revised = await new ReviseCommitmentCommandHandler(new CommitmentMutationGuard(store, store, store, actor), history, actor, ip,
                new FixedClock()).Handle(new ReviseCommitmentCommand(store.Commitment!.MemberOrchardId, store.Commitment.Id, action == "raise" ? 20m : 5m,
                null, null, store.Commitment.RowVersion, null, confirmed), CancellationToken.None);
            error = revised.IsSuccess ? null : revised.Error;
        }
        Assert.That(error?.Code, Is.EqualTo(code));
        Assert.That(history.Histories, code is null ? Is.Not.Empty : Is.Empty);
    }
}
