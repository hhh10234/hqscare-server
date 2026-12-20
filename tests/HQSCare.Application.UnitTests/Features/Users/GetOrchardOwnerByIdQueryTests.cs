using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Users;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Application.Features.Users.Queries.GetOrchardOwnerById;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public class GetOrchardOwnerByIdQueryTests
{
    private GetOrchardOwnerByIdQueryValidator _validator = null!;
    private FakeUserQueries _userQueries = null!;
    private GetOrchardOwnerByIdQueryHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetOrchardOwnerByIdQueryValidator();
        _userQueries = new FakeUserQueries();
        _handler = new GetOrchardOwnerByIdQueryHandler(_userQueries);
    }

    [Test]
    public void Validate_WhenIdIsEmpty_ShouldHaveIdRequiredError()
    {
        var query = new GetOrchardOwnerByIdQuery(Guid.Empty);
        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(UserValidationCodes.IdRequired);
    }

    [Test]
    public void Validate_WhenIdIsValid_ShouldNotHaveErrors()
    {
        var query = new GetOrchardOwnerByIdQuery(Guid.NewGuid());
        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public async Task Handle_WhenOwnerNotFound_ReturnsNotFoundError()
    {
        var targetId = Guid.NewGuid();
        var query = new GetOrchardOwnerByIdQuery(targetId);
        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(UserErrors.NotFound(targetId).Code));
        });
    }

    [Test]
    public async Task Handle_WhenOwnerFound_ReturnsSuccessWithDto()
    {
        var targetId = Guid.NewGuid();
        var expectedDto = new OrchardOwnerResponse(
            targetId,
            "orchard_owner",
            "owner@hqscare.com",
            "Owner Name",
            "0912345678",
            "OrchardOwner",
            true,
            DateTimeOffset.UtcNow,
            "AQIDBA==",
            Guid.NewGuid(),
            "Orchard Name",
            "Orchard Address",
            "Active",
            true);

        _userQueries.Owners[targetId] = expectedDto;

        var query = new GetOrchardOwnerByIdQuery(targetId);
        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.EqualTo(expectedDto));
        });
    }

    private sealed class FakeUserQueries : IUserQueries
    {
        public Dictionary<Guid, OrchardOwnerResponse> Owners { get; } = [];

        public Task<OrchardOwnerResponse?> GetOrchardOwnerByIdAsync(Guid id, CancellationToken ct = default)
        {
            Owners.TryGetValue(id, out var owner);
            return Task.FromResult(owner);
        }

        public Task<PaginatedList<OrchardOwnerResponse>> GetOrchardOwnersPagedAsync(int pageNumber, int pageSize, bool availableOnly = false, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<UserProfileResponse?> GetProfileAsync(Guid userId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<UserResponse?> GetByIdAsync(Guid id, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<PaginatedList<UserResponse>> GetPagedListAsync(int pageNumber, int pageSize, string? searchTerm = null, CancellationToken ct = default) => throw new NotImplementedException();
    }
}
