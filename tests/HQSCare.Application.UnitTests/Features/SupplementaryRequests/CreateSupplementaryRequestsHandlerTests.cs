using HQSCare.Application.Features.SupplementaryRequests;
using HQSCare.Application.Features.SupplementaryRequests.Commands.CreateSupplementaryRequests;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.SupplementaryRequests;

[TestFixture]
public class CreateSupplementaryRequestsHandlerTests
{
    private sealed class Store : ISupplementaryRequestContext, ISupplementaryRequestRepository, INotificationRepository
    {
        public SupplementaryItemContext? Context { get; set; }
        public List<SupplementaryRequest> Added { get; } = [];
        public List<Notification> Notifications { get; } = [];
        public Task<SupplementaryItemContext?> LoadAsync(Guid contractId, Guid itemId, IReadOnlyList<Guid> orchardIds, CancellationToken ct) => Task.FromResult(Context);
        public Task AddRangeAsync(IReadOnlyList<SupplementaryRequest> requests, CancellationToken ct) { Added.AddRange(requests); return Task.CompletedTask; }
        public Task AddRangeAsync(IReadOnlyList<Notification> notifications, CancellationToken ct) { Notifications.AddRange(notifications); return Task.CompletedTask; }
        public Task AddAsync(Notification notification, CancellationToken ct = default) { Notifications.Add(notification); return Task.CompletedTask; }
        public Task<Notification?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult<Notification?>(null);
    }
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 11, 22, 8, 0, 0, TimeSpan.Zero);
    }

    [TestCase("valid")]
    [TestCase("pending-qc")]
    [TestCase("ended")]
    [TestCase("foreign")]
    [TestCase("missing")]
    [TestCase("oversized-batch")]
    [TestCase("deadline-after-lock")]
    public async Task Handle_ReservationAndScope_StagesOnlySuccessfulBatch(string variant)
    {
        var day = new DateOnly(2026, 11, 22);
        var actor = new FakeCurrentUser(Guid.NewGuid());
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var contract = OutputContract.Create("SUP-UNIT", "Buyer", day, day.AddMonths(1)).Value;
        var item = contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade A", 100m, 1m, day.AddDays(2)).Value;
        var store = new Store
        {
            Context = new SupplementaryItemContext(item, contract, 60m,
                variant == "pending-qc" ? [new SupplementaryReservationData(40m, 40m, 40m, day.AddDays(-1))] : [],
                variant == "foreign" ? new Dictionary<Guid, Guid> { [first] = Guid.NewGuid() } :
                    new Dictionary<Guid, Guid> { [first] = Guid.NewGuid(), [second] = Guid.NewGuid() })
        };
        if (variant == "missing") { store.Context = null; }
        if (variant == "ended") { Assert.That(contract.CloseShort(day, "The buyer stopped", false, null, DateTimeOffset.UtcNow).IsSuccess, Is.True); }
        var history = new FakeChangeHistoryRepository();
        var command = new CreateSupplementaryRequestsCommand(contract.Id, item.Id,
            [new SupplementaryRecipient(first, 10m), new SupplementaryRecipient(second, 10m)], day,
            "Replacement information", "Separate note");
        if (variant == "oversized-batch")
        {
            command = command with { Recipients = [new SupplementaryRecipient(first, decimal.MaxValue), new SupplementaryRecipient(second, decimal.MaxValue)] };
        }
        if (variant == "deadline-after-lock") { command = command with { DeliveryDeadline = day.AddDays(-1) }; }
        var result = await new CreateSupplementaryRequestsCommandHandler(store, store, history, store, actor,
            new FakeClientIpProvider("198.51.100.42"), new Clock()).Handle(command, CancellationToken.None);
        if (variant == "valid")
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(store.Added, Has.Count.EqualTo(2));
                Assert.That(store.Notifications, Has.Count.EqualTo(2));
                Assert.That(history.Histories, Has.Count.EqualTo(2));
                Assert.That(history.Histories.All(h => h.ChangedBy == actor.Id), Is.True);
                Assert.That(store.Added.All(r => r.ResponseInformation == "Replacement information" && r.Notes == "Separate note"), Is.True);
                Assert.That(item.RequiredQuantity, Is.EqualTo(100m));
            });
        }
        else
        {
            Assert.That(result.IsFailure, Is.True);
            var code = variant is "pending-qc" or "oversized-batch" ? "SupplementaryRequest.QuantityExceedsRemaining" :
                variant == "ended" ? "OutputContract.ContractNotOpen" : variant == "deadline-after-lock" ? "Common.ValidationFailed" : variant == "foreign" ? "MemberOrchard.NotFound" : "OutputContract.NotFound";
            Assert.That(result.Error.Code, Is.EqualTo(code));
            Assert.That(store.Added, Is.Empty);
            Assert.That(store.Notifications, Is.Empty);
            Assert.That(history.Histories, Is.Empty);
        }
    }
}
