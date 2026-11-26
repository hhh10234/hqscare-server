using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.Users.Commands.ResetOrchardOwnerAccess;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Events;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public class ResetOrchardOwnerAccessCommandTests
{
    private static readonly string[] _issueThenDiscard = ["issue", "discard"];
    private FakeUserRepository _users = null!;
    private FakeChangeHistoryRepository _history = null!;
    private FakeTokenRevocationService _revocation = null!;
    private RecordingAccessResetTokens _tokens = null!;
    private RecordingAccessResetMail _mail = null!;
    private FakeCurrentUser _actor = null!;
    private FakeTimeProvider _clock = null!;
    private ResetOrchardOwnerAccessCommandHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _users = new FakeUserRepository();
        _history = new FakeChangeHistoryRepository();
        _revocation = new FakeTokenRevocationService();
        _tokens = new RecordingAccessResetTokens();
        _mail = new RecordingAccessResetMail();
        _actor = new FakeCurrentUser(Guid.NewGuid());
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 26, 3, 0, 0, TimeSpan.Zero));
        var services = new TestServiceProvider();
        services.Register<IUserRepository>(_users);
        services.Register<IChangeHistoryRepository>(_history);
        services.Register<ITokenRevocationService>(_revocation);
        services.Register<IAccessResetTokenService>(_tokens);
        services.Register<IAccessResetMail>(_mail);
        services.Register<ICurrentUser>(_actor);
        services.Register<TimeProvider>(_clock);
        _handler = TestHandlerFactory.Create<ResetOrchardOwnerAccessCommandHandler>(services);
    }

    private User VerifiedOwner()
    {
        var user = User.Create("owner", "owner@test.com", "old_hash", "Owner");
        user.MarkEmailVerified(_clock.GetUtcNow().AddDays(-1));
        return user;
    }

    [Test]
    public async Task Handle_WhenTargetMissing_ReturnsNotFoundWithoutSideEffects()
    {
        var id = Guid.NewGuid();

        var result = await _handler.Handle(new ResetOrchardOwnerAccessCommand(id, true, "Verified", [1]), CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(UserErrors.NotFound(id)));
        AssertNoSideEffects();
    }

    [Test]
    public async Task Handle_WhenTargetNotOwner_ReturnsRoleBoundaryFailure()
    {
        var user = User.Create("representative", "rep@test.com", "old_hash", "Representative", role: Roles.CooperativeRepresentative);
        user.MarkEmailVerified(_clock.GetUtcNow());
        await _users.AddAsync(user);

        var result = await _handler.Handle(new ResetOrchardOwnerAccessCommand(user.Id, true, "Verified", user.RowVersion), CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(UserErrors.CannotModifyNonOrchardOwner));
        AssertNoSideEffects();
    }

    [Test]
    public async Task Handle_WhenVersionStale_ReturnsConflictBeforeStatusChecks()
    {
        var user = VerifiedOwner();
        user.Deactivate(_clock.GetUtcNow());
        await _users.AddAsync(user);

        var result = await _handler.Handle(new ResetOrchardOwnerAccessCommand(user.Id, true, "Verified", [99]), CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
        AssertNoSideEffects();
    }

    [Test]
    public async Task Handle_WhenInactive_ReturnsAccountInactive()
    {
        var user = VerifiedOwner();
        user.Deactivate(_clock.GetUtcNow());
        await _users.AddAsync(user);

        var result = await _handler.Handle(new ResetOrchardOwnerAccessCommand(user.Id, true, "Verified", user.RowVersion), CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(UserErrors.AccountInactive));
        AssertNoSideEffects();
    }

    [Test]
    public async Task Handle_WhenEmailNotVerified_ReturnsContactEmailNotVerified()
    {
        var user = User.Create("owner", "owner@test.com", "old_hash", "Owner");
        await _users.AddAsync(user);

        var result = await _handler.Handle(new ResetOrchardOwnerAccessCommand(user.Id, true, "Verified", user.RowVersion), CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(UserErrors.ContactEmailNotVerified));
        AssertNoSideEffects();
    }

    [Test]
    public async Task Handle_WhenMailDeliveryFails_DiscardsTokenAndChangesNothing()
    {
        var user = VerifiedOwner();
        var refresh = RefreshToken.Create(user.Id, "refresh_hash", _clock.GetUtcNow().AddDays(1), _clock.GetUtcNow(), Guid.NewGuid());
        user.AddRefreshToken(refresh);
        await _users.AddAsync(user);
        _mail.Deliver = false;

        var result = await _handler.Handle(new ResetOrchardOwnerAccessCommand(user.Id, true, "Verified", user.RowVersion), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(UserErrors.AccessResetDeliveryFailed));
            Assert.That(_tokens.Calls, Is.EqualTo(_issueThenDiscard));
            Assert.That(_tokens.Challenges, Is.Empty);
            Assert.That(user.MustChangePassword, Is.False);
            Assert.That(refresh.IsRevoked, Is.False);
            Assert.That(_revocation.RevocationCutoffs, Is.Empty);
            Assert.That(_history.ChangeHistories, Is.Empty);
            Assert.That(user.DomainEvents, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenDelivered_RequiresPasswordChangeRevokesSessionsAndDefersActivation()
    {
        var user = VerifiedOwner();
        var refresh = RefreshToken.Create(user.Id, "refresh_hash", _clock.GetUtcNow().AddDays(1), _clock.GetUtcNow(), Guid.NewGuid());
        user.AddRefreshToken(refresh);
        await _users.AddAsync(user);

        var result = await _handler.Handle(new ResetOrchardOwnerAccessCommand(user.Id, true, "  Identity checked  ", user.RowVersion), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var (email, link) = _mail.Sent.Single();
        var token = link[(link.IndexOf("token=", StringComparison.Ordinal) + "token=".Length)..];
        var challenge = _tokens.Challenges[user.Id];
        var resetEvent = user.DomainEvents.OfType<OrchardOwnerAccessResetDomainEvent>().Single();
        var audit = _history.ChangeHistories.Single();
        Assert.Multiple(() =>
        {
            Assert.That(email, Is.EqualTo("owner@test.com"));
            Assert.That(AccessResetToken.TryParse(token, out var tokenUser), Is.True);
            Assert.That(tokenUser, Is.EqualTo(user.Id));
            Assert.That(challenge.Hash, Is.EqualTo(AccessResetToken.Hash(token)));
            Assert.That(challenge.Binding, Is.EqualTo(AccessResetToken.Binding("old_hash")));
            Assert.That(challenge.Active, Is.False, "Activation happens only after the reset commits.");
            Assert.That(resetEvent.UserId, Is.EqualTo(user.Id));
            Assert.That(resetEvent.ResetTokenHash, Is.EqualTo(challenge.Hash));
            Assert.That(user.MustChangePassword, Is.True);
            Assert.That(user.PasswordHash, Is.EqualTo("old_hash"));
            Assert.That(user.HasTemporaryPassword, Is.False);
            Assert.That(refresh.IsRevoked, Is.True);
            Assert.That(_revocation.RevocationCutoffs.ContainsKey(user.Id), Is.True);
            Assert.That(audit.ChangedBy, Is.EqualTo(_actor.Id));
            Assert.That(audit.Reason, Is.EqualTo("Identity checked"));
            Assert.That(audit.ChangedFields, Is.EqualTo("MustChangePassword,Sessions"));
            Assert.That(audit.NewValues, Does.Not.Contain(token));
            Assert.That(audit.NewValues, Does.Not.Contain(challenge.Hash));
        });
    }

    private void AssertNoSideEffects()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_tokens.Calls, Is.Empty);
            Assert.That(_mail.Sent, Is.Empty);
            Assert.That(_revocation.RevocationCutoffs, Is.Empty);
            Assert.That(_history.ChangeHistories, Is.Empty);
        });
    }
}
