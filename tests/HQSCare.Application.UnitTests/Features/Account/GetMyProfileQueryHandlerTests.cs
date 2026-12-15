using HQSCare.Application.Features.Account.Queries.GetMyProfile;
using HQSCare.Application.Features.Users;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Account;

[TestFixture]
public class GetMyProfileQueryHandlerTests
{
    private FakeUserQueries _userQueries;
    private FakePasswordChangeGateService _passwordChangeGateService;

    [SetUp]
    public void SetUp()
    {
        _userQueries = new FakeUserQueries();
        _passwordChangeGateService = new FakePasswordChangeGateService();
    }

    [Test]
    public async Task Handle_WhenUserNotFound_ReturnsNotFound()
    {
        var userId = Guid.NewGuid();
        var currentUser = new FakeCurrentUser(userId);
        var handler = new GetMyProfileQueryHandler(
            currentUser,
            _userQueries,
            _passwordChangeGateService);

        var result = await handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(UserErrors.NotFound(userId).Code));
    }

    [Test]
    public async Task Handle_WhenUserFound_ReturnsEnrichedProfileWithMustChangePasswordAndOrchard()
    {
        var userId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var currentUser = new FakeCurrentUser(userId);

        var profile = new UserProfileResponse(
            userId,
            "test_user",
            "test@hqscare.com",
            "Test Full Name",
            "0901234567",
            Roles.OrchardOwner,
            RowVersion: [1, 2, 3, 4],
            MustChangePassword: false,
            OrchardId: orchardId,
            OrchardName: "Mekong Orchard",
            OrchardAddress: "123 Riverside");
        _userQueries.Profiles[userId] = profile;

        await _passwordChangeGateService.SetMustChangePasswordAsync(userId);

        var handler = new GetMyProfileQueryHandler(
            currentUser,
            _userQueries,
            _passwordChangeGateService);

        var result = await handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.MustChangePassword, Is.True);
            Assert.That(result.Value.OrchardId, Is.EqualTo(orchardId));
            Assert.That(result.Value.OrchardName, Is.EqualTo("Mekong Orchard"));
            Assert.That(result.Value.OrchardAddress, Is.EqualTo("123 Riverside"));
            Assert.That(result.Value.RowVersion, Is.EqualTo(new byte[] { 1, 2, 3, 4 }));
        });
    }

    [Test]
    public async Task Handle_WhenMustChangePasswordIsFalse_ReturnsMustChangePasswordFalse()
    {
        var userId = Guid.NewGuid();
        var currentUser = new FakeCurrentUser(userId);

        var profile = new UserProfileResponse(
            userId,
            "member_user",
            "member@hqscare.com",
            "Member Name",
            null,
            Roles.CooperativeRepresentative,
            RowVersion: [5, 6, 7, 8]);
        _userQueries.Profiles[userId] = profile;

        var handler = new GetMyProfileQueryHandler(
            currentUser,
            _userQueries,
            _passwordChangeGateService);

        var result = await handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.MustChangePassword, Is.False);
            Assert.That(result.Value.OrchardId, Is.Null);
        });
    }

    private sealed class FakeUserQueries : IUserQueries
    {
        public Dictionary<Guid, UserProfileResponse> Profiles { get; } = [];

        public Task<UserProfileResponse?> GetProfileAsync(Guid userId, CancellationToken ct = default)
        {
            Profiles.TryGetValue(userId, out var profile);
            return Task.FromResult(profile);
        }

        public Task<UserResponse?> GetByIdAsync(Guid id, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<HQSCare.Application.Common.Models.PaginatedList<UserResponse>> GetPagedListAsync(int pageNumber, int pageSize, string? searchTerm = null, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<HQSCare.Application.Features.Users.Contracts.OrchardOwnerResponse?> GetOrchardOwnerByIdAsync(Guid id, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<HQSCare.Application.Common.Models.PaginatedList<HQSCare.Application.Features.Users.Contracts.OrchardOwnerResponse>> GetOrchardOwnersPagedAsync(int pageNumber, int pageSize, bool availableOnly = false, CancellationToken ct = default) => throw new NotImplementedException();
    }
}
