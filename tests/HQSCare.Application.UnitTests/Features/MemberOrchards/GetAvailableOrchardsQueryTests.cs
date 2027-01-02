using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.MemberOrchards;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Application.Features.MemberOrchards.Queries.GetAvailableOrchards;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.MemberOrchards;

[TestFixture]
public class GetAvailableOrchardsQueryTests
{
    private DefaultPaginatedQueryValidator _validator = null!;
    private FakeMemberOrchardQueries _queries = null!;
    private GetAvailableOrchardsQueryHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = DefaultPaginatedQueryValidator.Instance;
        _queries = new FakeMemberOrchardQueries();
        _handler = new GetAvailableOrchardsQueryHandler(_queries);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Validate_WhenPageNumberLessThan1_ShouldHavePageNumberOutOfRangeError(int pageNumber)
    {
        var query = new GetAvailableOrchardsQuery { PageNumber = pageNumber, PageSize = 10 };
        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(101)]
    public void Validate_WhenPageSizeOutOfRange_ShouldHavePageSizeOutOfRangeError(int pageSize)
    {
        var query = new GetAvailableOrchardsQuery { PageNumber = 1, PageSize = pageSize };
        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }

    [Test]
    public void Validate_WhenQueryIsValid_ShouldNotHaveErrors()
    {
        var query = new GetAvailableOrchardsQuery { PageNumber = 1, PageSize = 20 };
        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public async Task Handle_WhenValidQuery_ReturnsPaginatedList()
    {
        var pagedResult = new PaginatedList<MemberOrchardResponse>([], 0, 1, 10);
        _queries.PagedResult = pagedResult;

        var query = new GetAvailableOrchardsQuery { PageNumber = 1, PageSize = 10 };
        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.EqualTo(pagedResult));
        });
    }

    private sealed class FakeMemberOrchardQueries : IMemberOrchardQueries
    {
        public Task<PaginatedList<OwnedOrchardResponse>> GetOwnedPagedAsync(
            Guid ownerId, int pageNumber, int pageSize, string? searchTerm,
            CancellationToken ct = default) => throw new NotSupportedException();

        public Task<MemberOrchardDetailResponse?> GetByIdAsync(Guid id, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<PaginatedList<MemberOrchardDetailResponse>> GetPagedListAsync(
            int pageNumber, int pageSize, string? searchTerm, HQSCare.Domain.Enums.OrchardStatus? status,
            CancellationToken ct = default) => throw new NotSupportedException();

        public PaginatedList<MemberOrchardResponse> PagedResult { get; set; } = new([], 0, 1, 10);

        public Task<PaginatedList<MemberOrchardResponse>> GetAvailableOrchardsPagedAsync(int pageNumber, int pageSize, CancellationToken ct = default)
        {
            return Task.FromResult(PagedResult);
        }
    }
}
