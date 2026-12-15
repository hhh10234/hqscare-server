using HQSCare.Application.Features.Commitments;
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
        public Task<OutputCommitment?> GetByIdAsync(Guid orchardId, Guid id, CancellationToken ct) => Task.FromResult(Commitment);
        public Task<OutputContract?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult<OutputContract?>(Contract);
        public Task<OutputContract?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult<OutputContract?>(Contract);
        public Task AddAsync(OutputContract contract, CancellationToken ct = default) => Task.CompletedTask;
        public CommitmentAllocationInfo? Allocation { get; set; }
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
            ? await new WithdrawCommitmentCommandHandler(guard, history, actor, ip, new FixedClock()).Handle(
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
            ? await new WithdrawCommitmentCommandHandler(guard, history, actor, ip, TimeProvider.System).Handle(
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
            _ => (await new WithdrawCommitmentCommandHandler(guard, history, actor, ip, new FixedClock()).Handle(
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
            ? await new WithdrawCommitmentCommandHandler(guard, new FakeChangeHistoryRepository(), actor, ip, new FixedClock()).Handle(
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
}
