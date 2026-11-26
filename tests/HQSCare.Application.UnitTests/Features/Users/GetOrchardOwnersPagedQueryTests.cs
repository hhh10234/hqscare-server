using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Users;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Application.Features.Users.Queries.GetOrchardOwnersPaged;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public class GetOrchardOwnersPagedQueryTests
{
    private GetOrchardOwnersPagedQueryValidator _validator = null!;
    private FakeUserQueries _userQueries = null!;
    private GetOrchardOwnersPagedQueryHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetOrchardOwnersPagedQueryValidator();
        _userQueries = new FakeUserQueries();
        _handler = new GetOrchardOwnersPagedQueryHandler(_userQueries);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Validate_WhenPageNumberLessThan1_ShouldHavePageNumberOutOfRangeError(int pageNumber)
    {
        var query = new GetOrchardOwnersPagedQuery { PageNumber = pageNumber, PageSize = 10 };
        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(101)]
    public void Validate_WhenPageSizeOutOfRange_ShouldHavePageSizeOutOfRangeError(int pageSize)
    {
        var query = new GetOrchardOwnersPagedQuery { PageNumber = 1, PageSize = pageSize };
        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }

    [Test]
    public void Validate_WhenQueryIsValid_ShouldNotHaveErrors()
    {
        var query = new GetOrchardOwnersPagedQuery { PageNumber = 1, PageSize = 20 };
        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public async Task Handle_WhenAvailableOnlyRequested_ForwardsFilterAndReturnsPaginatedList()
    {
        var pagedResult = new PaginatedList<OrchardOwnerDto>([], 0, 1, 10);
        _userQueries.PagedResult = pagedResult;

        var query = new GetOrchardOwnersPagedQuery { PageNumber = 1, PageSize = 10, AvailableOnly = true };
        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.EqualTo(pagedResult));
            Assert.That(_userQueries.AvailableOnly, Is.True);
        });
    }

    private sealed class FakeUserQueries : IUserQueries
    {
        public bool AvailableOnly { get; private set; }

        public PaginatedList<OrchardOwnerDto> PagedResult { get; set; } = new([], 0, 1, 10);

        public Task<PaginatedList<OrchardOwnerDto>> GetOrchardOwnersPagedAsync(int pageNumber, int pageSize, bool availableOnly = false, CancellationToken ct = default)
        {
            AvailableOnly = availableOnly;
            return Task.FromResult(PagedResult);
        }

        public Task<OrchardOwnerDto?> GetOrchardOwnerByIdAsync(Guid id, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<UserProfileDto?> GetProfileAsync(Guid userId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<UserDto?> GetByIdAsync(Guid id, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<PaginatedList<UserDto>> GetPagedListAsync(int pageNumber, int pageSize, string? searchTerm = null, CancellationToken ct = default) => throw new NotImplementedException();
    }
}
