using System.Text.Json;
using HQSCare.Application.Features.MemberOrchards.Commands.RegisterMemberOrchard;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Constants;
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
            _orchards, _users, _histories, new FakeCurrentUser(_actorId), _clock);
    }

    [Test]
    public async Task Handle_WhenValid_RegistersNormalizedAssignedOrchardAndActorHistory()
    {
        var command = new RegisterMemberOrchardCommand(
            " orchard-001 ", " Example Orchard ", " Example Address ", 1500.25m, "  ", _owner.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var orchard = _orchards.Orchards.Single();
        var history = _histories.Histories.Single();
        using var snapshot = JsonDocument.Parse(history.NewValues!);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Id, Is.EqualTo(orchard.Id));
            Assert.That(orchard.OrchardCode, Is.EqualTo("ORCHARD-001"));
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
            Assert.That(snapshot.RootElement.GetProperty("Orchard").GetProperty("OrchardCode").GetString(), Is.EqualTo("ORCHARD-001"));
        });
    }

    [Test]
    public async Task Handle_WhenNormalizedCodeExists_ReturnsConflictWithoutAddingHistory()
    {
        _orchards.Orchards.Add(MemberOrchard.Create("ORCHARD-001", "Existing", "Address"));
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
    public async Task Handle_WhenNameAlreadyUsedWithDifferentCode_CreatesOrchardAndHistory()
    {
        _orchards.Orchards.Add(MemberOrchard.Create("EXISTING", "Existing Orchard", "Address"));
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

    [TestCase("missing")]
    [TestCase("deleted")]
    [TestCase("wrong-role")]
    [TestCase("inactive")]
    [TestCase("assigned")]
    public async Task Handle_WhenTargetIneligible_RejectsWithoutOrchardOrHistory(string state)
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
                _orchards.Orchards.Add(MemberOrchard.Create("EXISTING", "Existing", "Address", ownerId: targetId));
                expected = MemberOrchardErrors.OwnerAlreadyAssigned;
                break;
        }

        var beforeCount = _orchards.Orchards.Count;
        var result = await _handler.Handle(
            new RegisterMemberOrchardCommand("NEW", "New", "Address", null, null, targetId), CancellationToken.None);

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
