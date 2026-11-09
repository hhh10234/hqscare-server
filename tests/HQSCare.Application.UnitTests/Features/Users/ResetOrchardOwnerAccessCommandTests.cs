using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Features.Users.Commands.ResetOrchardOwnerAccess;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Events;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public class ResetOrchardOwnerAccessCommandTests
{
    private FakeUserRepository _users = null!;
    private FakeChangeHistoryRepository _history = null!;
    private FakeTokenRevocationService _revocation = null!;
    private FakePasswordHasher _hasher = null!;
    private FakeCurrentUser _actor = null!;
    private FakeTimeProvider _clock = null!;
    private RecordingLogger<ResetOrchardOwnerAccessCommandHandler> _logger = null!;
    private ResetOrchardOwnerAccessCommandHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _users = new FakeUserRepository();
        _history = new FakeChangeHistoryRepository();
        _revocation = new FakeTokenRevocationService();
        _hasher = new FakePasswordHasher();
        _actor = new FakeCurrentUser(Guid.NewGuid());
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 8, 0, 0, 0, TimeSpan.Zero));
        _logger = new RecordingLogger<ResetOrchardOwnerAccessCommandHandler>();
        var services = new TestServiceProvider();
        services.Register<IUserRepository>(_users);
        services.Register<IChangeHistoryRepository>(_history);
        services.Register<ITokenRevocationService>(_revocation);
        services.Register<IPasswordHasher>(_hasher);
        services.Register<ICurrentUser>(_actor);
        services.Register<TimeProvider>(_clock);
        services.Register<IClientIpProvider>(new FakeClientIpProvider("10.0.0.9"));
        services.Register<ISecurityLogCollector>(new SecurityLogCollector());
        services.Register<ILogger<ResetOrchardOwnerAccessCommandHandler>>(_logger);
        _handler = TestHandlerFactory.Create<ResetOrchardOwnerAccessCommandHandler>(services);
    }

    [Test]
    public async Task Handle_WhenTargetMissing_ReturnsNotFoundWithoutMutation()
    {
        var id = Guid.NewGuid();
        var result = await _handler.Handle(new ResetOrchardOwnerAccessCommand(id, true, "Verified", [1]), CancellationToken.None);
        Assert.That(result.Error, Is.EqualTo(UserErrors.NotFound(id)));
        Assert.That(_history.ChangeHistories, Is.Empty);
    }

    [Test]
    public async Task Handle_WhenTargetNotOwner_ReturnsRoleBoundaryFailure()
    {
        var user = User.Create("representative", "rep@test.com", "old_hash", "Representative", role: Roles.CooperativeRepresentative);
        await _users.AddAsync(user);
        var result = await _handler.Handle(new ResetOrchardOwnerAccessCommand(user.Id, true, "Verified", user.RowVersion), CancellationToken.None);
        Assert.That(result.Error, Is.EqualTo(UserErrors.CannotModifyNonOrchardOwner));
        Assert.That(user.PasswordHash, Is.EqualTo("old_hash"));
    }

    [Test]
    public async Task Handle_WhenInactive_ReturnsConflictWithoutReset()
    {
        var user = User.Create("owner", "owner@test.com", "old_hash", "Owner");
        user.Deactivate(_clock.GetUtcNow());
        await _users.AddAsync(user);
        var result = await _handler.Handle(new ResetOrchardOwnerAccessCommand(user.Id, true, "Verified", user.RowVersion), CancellationToken.None);
        Assert.That(result.Error, Is.EqualTo(UserErrors.AccountInactive));
        Assert.That(user.PasswordHash, Is.EqualTo("old_hash"));
        Assert.That(_history.ChangeHistories, Is.Empty);
    }

    [Test]
    public async Task Handle_WhenVersionStale_ReturnsConflictWithoutReset()
    {
        var user = User.Create("owner", "owner@test.com", "old_hash", "Owner");
        await _users.AddAsync(user);
        var result = await _handler.Handle(new ResetOrchardOwnerAccessCommand(user.Id, true, "Verified", [99]), CancellationToken.None);
        Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
        Assert.That(user.PasswordHash, Is.EqualTo("old_hash"));
        Assert.That(_revocation.RevocationCutoffs, Is.Empty);
    }

    [Test]
    public async Task Handle_WhenValid_ReturnsNewCredentialAndRecordsOnlyNonSecretAudit()
    {
        var user = User.Create("owner", "owner@test.com", "old_hash", "Owner");
        var token = RefreshToken.Create(user.Id, "refresh_hash", _clock.GetUtcNow().AddDays(1), _clock.GetUtcNow(), Guid.NewGuid());
        user.AddRefreshToken(token);
        await _users.AddAsync(user);

        var result = await _handler.Handle(new ResetOrchardOwnerAccessCommand(user.Id, true, "  Identity checked  ", user.RowVersion), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var password = result.Value.TemporaryPassword;
        Assert.Multiple(() =>
        {
            Assert.That(password.Length, Is.EqualTo(52));
            Assert.That(_hasher.VerifyHashedPassword(user.PasswordHash, password), Is.EqualTo(PasswordCheckResult.Success));
            Assert.That(user.HasTemporaryPassword, Is.True);
            Assert.That(user.TemporaryPasswordConsumed, Is.False);
            Assert.That(user.MustChangePassword, Is.True);
            Assert.That(token.IsRevoked, Is.True);
            Assert.That(_revocation.RevocationCutoffs.ContainsKey(user.Id), Is.True);
            Assert.That(user.DomainEvents.OfType<OrchardOwnerAccessResetDomainEvent>().Count(), Is.EqualTo(1));
            Assert.That(_history.ChangeHistories, Has.Count.EqualTo(1));
            Assert.That(_history.ChangeHistories[0].ChangedBy, Is.EqualTo(_actor.Id));
            Assert.That(_history.ChangeHistories[0].Reason, Is.EqualTo("Identity checked"));
            Assert.That(_history.ChangeHistories[0].NewValues?.Contains(password, StringComparison.Ordinal), Is.False);
            Assert.That(_history.ChangeHistories[0].NewValues?.Contains(user.PasswordHash, StringComparison.Ordinal), Is.False);
            Assert.That(_logger.Entries, Is.Empty);
        });
    }
}
