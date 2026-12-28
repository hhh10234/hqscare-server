using HQSCare.Application.Features.Allocations;
using HQSCare.Application.Features.Allocations.Commands.ApplyAllocation;
using HQSCare.Application.Features.Allocations.Common;
using HQSCare.Application.Features.Allocations.Contracts;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Allocations;

[TestFixture]
public class ApplyAllocationCommandHandlerTests
{
    private readonly Guid _supply = Guid.NewGuid();
    private readonly Guid _first = Guid.NewGuid();
    private readonly Guid _second = Guid.NewGuid();
    private readonly DateOnly _today = new(2026, 11, 17);

    // UC-027 Steps 6 and 6.1 (GBR-93): orchard 1 committed 50 and is raised to 70; orchard 2 keeps its 40.
    [TestCase(false)]
    [TestCase(null)]
    [TestCase(true)]
    public async Task Handle_AboveCommitment_ChangesNothingUntilItIsConfirmed(bool? confirmed)
    {
        var store = new Store(_first, _supply, _today);
        var patch = AllocationPatchCalculator.Calculate([new AllocationPair(_supply, _first, 60m), new AllocationPair(_supply, _second, 40m)],
            [new AllocationPair(_supply, _first, 70m)], [new AllocationPair(_supply, _first, 50m), new AllocationPair(_supply, _second, 40m)],
            [new AllocationSupplyItem(_supply, _supply)], [new AllocationItemTarget(_supply, 110m)]);
        var histories = new FakeChangeHistoryRepository();
        var handler = new ApplyAllocationCommandHandler(new Preview(patch), store, histories, store, new FakeCurrentUser(Guid.NewGuid()),
            new FakeClientIpProvider("198.51.100.42"), new FixedClock());

        var result = await handler.Handle(new ApplyAllocationCommand(Guid.NewGuid(), [new AllocationPair(_supply, _first, 70m)], "token", new byte[8], true, confirmed, null),
            CancellationToken.None);

        Assert.That(patch.FinalPairs.Single(p => p.MemberOrchardId == _second).Quantity, Is.EqualTo(40m));
        if (confirmed == true)
        {
            Assert.That(result.IsSuccess, Is.True, result.Error?.Code);
            Assert.That(store.Existing.AllocatedQuantity, Is.EqualTo(70m));
            Assert.That(histories.Histories, Has.Count.EqualTo(1));
            Assert.That(store.Notices, Has.Count.EqualTo(1));
            return;
        }
        Assert.Multiple(() =>
        {
            Assert.That(result.Error?.Code, Is.EqualTo("ContractAllocation.ConfirmationRequired"));
            Assert.That(store.Existing.AllocatedQuantity, Is.EqualTo(60m));
            Assert.That(histories.Histories, Is.Empty);
            Assert.That(store.Notices, Is.Empty);
        });
    }

    // UC-027 Step 6.1: more than the contract needs is only applied after the cooperative confirms it.
    [TestCase(null, "ContractAllocation.ConfirmationRequired")]
    [TestCase(true, null)]
    public async Task Handle_AboveTarget_NeedsItsOwnConfirmation(bool? confirmed, string? expected)
    {
        var store = new Store(_first, _supply, _today);
        var pair = new AllocationPair(_supply, _first, 200m);
        var patch = AllocationPatchCalculator.Calculate([new AllocationPair(_supply, _first, 60m)], [pair], [pair], [new AllocationSupplyItem(_supply, _supply)],
            [new AllocationItemTarget(_supply, 100m)]);
        var result = await new ApplyAllocationCommandHandler(new Preview(patch), store, new FakeChangeHistoryRepository(), store, new FakeCurrentUser(Guid.NewGuid()),
            new FakeClientIpProvider("198.51.100.42"), new FixedClock()).Handle(new ApplyAllocationCommand(Guid.NewGuid(), [pair], "token", new byte[8], true, true, null, confirmed),
            CancellationToken.None);
        Assert.That(result.Error?.Code is { Length: > 0 } code ? code : null, Is.EqualTo(expected));
        Assert.That(store.Existing.AllocatedQuantity, Is.EqualTo(confirmed == true ? 200m : 60m));
    }

    // UC-027 Step 9: applying the same plan again changes nothing.
    [Test]
    public async Task Handle_SamePlan_WritesNoHistoryAndNoNotice()
    {
        var store = new Store(_first, _supply, _today);
        var pair = new AllocationPair(_supply, _first, 60m);
        var patch = AllocationPatchCalculator.Calculate([pair], [pair], [pair], [new AllocationSupplyItem(_supply, _supply)], [new AllocationItemTarget(_supply, 60m)]);
        var histories = new FakeChangeHistoryRepository();
        var result = await new ApplyAllocationCommandHandler(new Preview(patch), store, histories, store, new FakeCurrentUser(Guid.NewGuid()),
            new FakeClientIpProvider("198.51.100.42"), new FixedClock()).Handle(new ApplyAllocationCommand(Guid.NewGuid(), [pair], "token", new byte[8], null, null, null), CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True, result.Error?.Code);
            Assert.That(store.Existing.AllocatedQuantity, Is.EqualTo(60m));
            Assert.That(histories.Histories, Is.Empty);
            Assert.That(store.Notices, Is.Empty);
        });
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 11, 17, 8, 0, 0, TimeSpan.Zero);
    }

    private sealed class Preview(AllocationPatchResult patch) : IAllocationPreviewService
    {
        public Task<Result<AllocationPatchResult>> ValidateSnapshotAsync(Guid contractId, IReadOnlyList<AllocationPair> pairs, string snapshotToken, byte[] rowVersion, CancellationToken ct) =>
            Task.FromResult(Result.Success(patch));

        public Task<Result<AllocationPreviewResponse>> PreviewAsync(Guid contractId, IReadOnlyList<AllocationPair> pairs, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class Store(Guid orchardId, Guid supplyId, DateOnly today) : IContractAllocationRepository, INotificationRepository
    {
        public ContractAllocation Existing { get; } = ContractAllocation.Create(orchardId, supplyId, 60m, today).Value;

        public Task<IReadOnlyList<ContractAllocation>> GetForContractAsync(Guid contractId, CancellationToken ct) => Task.FromResult<IReadOnlyList<ContractAllocation>>([Existing]);

        public Task AddRangeAsync(IReadOnlyList<ContractAllocation> allocations, CancellationToken ct) => Task.CompletedTask;

        public Task<IReadOnlyDictionary<Guid, Guid>> GetOwnersAsync(IReadOnlyList<Guid> orchardIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, Guid>>(orchardIds.ToDictionary(id => id, _ => Guid.NewGuid()));

        public List<Notification> Notices { get; } = [];

        public Task<Notification?> GetByIdAsync(Guid id, CancellationToken ct = default) => throw new NotSupportedException();

        public Task AddAsync(Notification notification, CancellationToken ct = default) => throw new NotSupportedException();

        public Task AddRangeAsync(IReadOnlyList<Notification> notifications, CancellationToken ct)
        {
            Notices.AddRange(notifications);
            return Task.CompletedTask;
        }
    }
}
