using System.Text.Json;
using HQSCare.Application.Features.MemberOrchards.Commands.RegisterMemberOrchard;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.MemberOrchards;

[TestFixture]
public class RegisterMemberOrchardCommandTests
{
    private FakeMemberOrchardRepository _orchards = null!;
    private RecordingChangeHistoryRepository _histories = null!;
    private FakeTimeProvider _clock = null!;
    private Guid _actorId;
    private FakeUserRepository _users = null!;
    private User _owner = null!;
    private RegisterMemberOrchardCommandHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _orchards = new FakeMemberOrchardRepository();
        _users = new FakeUserRepository();
        _owner = User.Create("owner_user", "owner@example.com", "hash", "Owner", "0912345678", Roles.OrchardOwner);
        _users.Users.Add(_owner);
        _histories = new RecordingChangeHistoryRepository();
        _actorId = Guid.NewGuid();
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 10, 27, 8, 0, 0, TimeSpan.Zero));
        _handler = new RegisterMemberOrchardCommandHandler(
            _orchards, _orchards, _users, _histories, new FakeCurrentUser(_actorId), _clock);
    }

    [TestCase(" orchard-001 ")]
    [TestCase(null)]
    public async Task Handle_WhenValid_RegistersNormalizedAssignedOrchardAndActorHistory(string? code)
    {
        var command = new RegisterMemberOrchardCommand(
            code, " Example Orchard ", " Example Address ", 1500.25m, "  ", _owner.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var orchard = _orchards.Orchards.Single();
        var history = _histories.Histories.Single();
        using var snapshot = JsonDocument.Parse(history.NewValues!);

        if (code is null)
        {
            Assert.That(_orchards.LegacyCodes[orchard.Id], Does.Match("^BRIDGED_[0-9A-F]{32}$"));
        }
        else
        {
            Assert.That(_orchards.LegacyCodes[orchard.Id], Is.EqualTo("ORCHARD-001"));
        }

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Id, Is.EqualTo(orchard.Id).And.Not.EqualTo(Guid.Empty));
            Assert.That(result.Value.OrchardCode, Is.EqualTo(_orchards.LegacyCodes[orchard.Id]));
            Assert.That(result.Value.Status, Is.EqualTo(OrchardStatus.Active));
            Assert.That(orchard.OrchardName, Is.EqualTo("Example Orchard"));
            Assert.That(orchard.Address, Is.EqualTo("Example Address"));
            Assert.That(orchard.ApproximateArea, Is.EqualTo(1500.25m));
            Assert.That(orchard.ContactInformation, Is.Null);
            Assert.That(orchard.OwnerId, Is.EqualTo(_owner.Id));
            Assert.That(orchard.Boundary, Is.Null);
            Assert.That(orchard.Status, Is.EqualTo(OrchardStatus.Active));
            Assert.That(history.EntityId, Is.EqualTo(orchard.Id));
            Assert.That(history.EntityType, Is.EqualTo(nameof(MemberOrchard)));
            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.ChangedBy, Is.EqualTo(_actorId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(_clock.GetUtcNow()));
            Assert.That(history.OldValues, Is.Null);
            Assert.That(snapshot.RootElement.GetProperty("Orchard").GetProperty("OrchardCode").GetString(), Is.EqualTo(_orchards.LegacyCodes[orchard.Id]));
            Assert.That(snapshot.RootElement.GetProperty("TargetOwnerId").GetGuid(), Is.EqualTo(_owner.Id));
        });
    }

    [Test]
    public async Task Handle_WhenNormalizedCodeExists_ReturnsConflictWithoutAddingHistory()
    {
        await _orchards.AddAsync(MemberOrchard.Create("Existing", "Address"), "ORCHARD-001", CancellationToken.None);
        var command = new RegisterMemberOrchardCommand(" orchard-001 ", "New", "Address", null, null, _owner.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.CodeAlreadyExistsCode));
            Assert.That(result.Error.Description, Does.Contain("ORCHARD-001").And.Contain("Existing"));
            Assert.That(_orchards.Orchards, Has.Count.EqualTo(1));
            Assert.That(_histories.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenGeneratedCodeCollides_UsesNextAvailableCode()
    {
        var candidates = new Queue<Guid>([Guid.NewGuid(), Guid.NewGuid()]);
        var firstCode = $"BRIDGED_{candidates.Peek():N}".ToUpperInvariant();
        var secondCode = $"BRIDGED_{candidates.Last():N}".ToUpperInvariant();
        await _orchards.AddAsync(MemberOrchard.Create("Existing", "Address"), firstCode, CancellationToken.None);
        var handler = new RegisterMemberOrchardCommandHandler(
            _orchards, _orchards, _users, _histories, new FakeCurrentUser(_actorId), _clock, candidates.Dequeue);
        var command = new RegisterMemberOrchardCommand(null, "New", "Address", null, null, _owner.Id);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var orchard = _orchards.Orchards.Single(o => o.Id == result.Value.Id);
        var history = _histories.Histories.Single();
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.OrchardCode, Is.EqualTo(secondCode));
            Assert.That(_orchards.LegacyCodes[orchard.Id], Is.EqualTo(secondCode));
            Assert.That(orchard.OwnerId, Is.EqualTo(_owner.Id));
            Assert.That(history.EntityId, Is.EqualTo(orchard.Id));
            Assert.That(history.ChangedBy, Is.EqualTo(_actorId));
        });
    }

    [Test]
    public async Task Handle_WhenGeneratedCodesAreExhausted_ReturnsConflictWithoutAddingHistory()
    {
        var candidate = Guid.NewGuid();
        await _orchards.AddAsync(MemberOrchard.Create("Existing", "Address"),
            $"BRIDGED_{candidate:N}".ToUpperInvariant(), CancellationToken.None);
        var attempts = 0;
        Guid NextGuid()
        {
            attempts++;
            return candidate;
        }

        var handler = new RegisterMemberOrchardCommandHandler(
            _orchards, _orchards, _users, _histories, new FakeCurrentUser(_actorId), _clock, NextGuid);
        var command = new RegisterMemberOrchardCommand(null, "New", "Address", null, null, _owner.Id);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CommonErrors.UniqueConstraintViolation));
            Assert.That(attempts, Is.EqualTo(5));
            Assert.That(_orchards.Orchards, Has.Count.EqualTo(1));
            Assert.That(_histories.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenNameAlreadyUsedWithDifferentCode_CreatesOrchardAndHistory()
    {
        await _orchards.AddAsync(MemberOrchard.Create("Existing Orchard", "Address"), "EXISTING", CancellationToken.None);
        var result = await _handler.Handle(
            new RegisterMemberOrchardCommand("NEW", " Existing Orchard ", "Address", null, null, _owner.Id),
            CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_orchards.Orchards, Has.Count.EqualTo(2));
        Assert.That(_orchards.Orchards.Last().OrchardName, Is.EqualTo("Existing Orchard"));
        Assert.That(_histories.Histories, Has.Count.EqualTo(1));
    }

    [Test]
    public void Handle_WhenCancelled_DoesNotAddOrchardOrHistory()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var command = new RegisterMemberOrchardCommand("NEW", "New", "Address", null, null, _owner.Id);

        Assert.ThrowsAsync<OperationCanceledException>(
            async () => await _handler.Handle(command, source.Token));
        Assert.Multiple(() =>
        {
            Assert.That(_orchards.Orchards, Is.Empty);
            Assert.That(_histories.Histories, Is.Empty);
        });
    }

    [TestCase("missing", "NEW")]
    [TestCase("deleted", "NEW")]
    [TestCase("wrong-role", "NEW")]
    [TestCase("inactive", "NEW")]
    [TestCase("assigned", "NEW")]
    [TestCase("missing", null)]
    [TestCase("deleted", null)]
    [TestCase("wrong-role", null)]
    [TestCase("inactive", null)]
    [TestCase("assigned", null)]
    public async Task Handle_WhenTargetIneligible_RejectsWithoutOrchardOrHistory(string state, string? code)
    {
        var targetId = _owner.Id;
        var expected = UserErrors.NotFound(targetId);
        switch (state)
        {
            case "missing":
                _users.Users.Clear();
                break;
            case "deleted":
                _owner.SoftDelete(_actorId, _clock.GetUtcNow());
                break;
            case "wrong-role":
                var representative = User.Create("rep_user", "rep@example.com", "hash", "Representative", role: Roles.CooperativeRepresentative);
                _users.Users.Add(representative);
                targetId = representative.Id;
                expected = UserErrors.NotFound(targetId);
                break;
            case "inactive":
                _owner.Deactivate(_clock.GetUtcNow());
                expected = MemberOrchardErrors.OwnerInactive;
                break;
            case "assigned":
                await _orchards.AddAsync(MemberOrchard.Create("Existing", "Address", ownerId: targetId),
                    "EXISTING", CancellationToken.None);
                expected = MemberOrchardErrors.OwnerAlreadyAssigned;
                break;
        }

        var beforeCount = _orchards.Orchards.Count;
        var result = await _handler.Handle(
            new RegisterMemberOrchardCommand(code, "New", "Address", null, null, targetId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(expected));
            Assert.That(_orchards.Orchards, Has.Count.EqualTo(beforeCount));
            Assert.That(_histories.Histories, Is.Empty);
        });
    }

    private sealed class RecordingChangeHistoryRepository : IChangeHistoryRepository
    {
        public List<ChangeHistory> Histories { get; } = [];

        public Task AddAsync(ChangeHistory history, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            Histories.Add(history);
            return Task.CompletedTask;
        }

        public Task AddRangeAsync(IEnumerable<ChangeHistory> histories, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            Histories.AddRange(histories);
            return Task.CompletedTask;
        }
    }
}
