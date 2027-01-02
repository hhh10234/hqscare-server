using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.MemberOrchards;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Application.Features.MemberOrchards.Queries.GetMemberOrchardsPaged;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.MemberOrchards;

[TestFixture]
public class GetMemberOrchardsPagedQueryTests
{
    [Test]
    public void Validate_WhenDefaultsUsed_AcceptsUnfilteredFirstPage()
    {
        var query = new GetMemberOrchardsPagedQuery();
        new GetMemberOrchardsPagedQueryValidator().TestValidate(query).ShouldNotHaveAnyValidationErrors();
        Assert.Multiple(() =>
        {
            Assert.That(query.PageNumber, Is.EqualTo(1));
            Assert.That(query.PageSize, Is.EqualTo(20));
            Assert.That(query.Status, Is.Null);
            Assert.That(query.SearchTerm, Is.Null);
        });
    }

    [TestCase(0, 20, CommonValidationCodes.PageNumberOutOfRange)]
    [TestCase(-1, 20, CommonValidationCodes.PageNumberOutOfRange)]
    [TestCase(1, 0, CommonValidationCodes.PageSizeOutOfRange)]
    [TestCase(1, 101, CommonValidationCodes.PageSizeOutOfRange)]
    [TestCase(21474838, 100, CommonValidationCodes.PageNumberOutOfRange)]
    [TestCase(int.MaxValue, 100, CommonValidationCodes.PageNumberOutOfRange)]
    public void Validate_WhenPaginationInvalid_ReturnsStableCode(int page, int size, string code)
    {
        var result = new GetMemberOrchardsPagedQueryValidator().TestValidate(
            new GetMemberOrchardsPagedQuery(page, size));
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Contain(code));
    }

    [TestCase(1, 1)]
    [TestCase(1, 100)]
    [TestCase(21474837, 100)]
    public void Validate_WhenPaginationAtBoundaries_AcceptsRequest(int page, int size)
    {
        new GetMemberOrchardsPagedQueryValidator().TestValidate(new GetMemberOrchardsPagedQuery(page, size))
            .ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenSearchTooLong_ReturnsSearchFieldCode()
    {
        new GetMemberOrchardsPagedQueryValidator().TestValidate(
                new GetMemberOrchardsPagedQuery(SearchTerm: new string('S', 101)))
            .ShouldHaveValidationErrorFor(q => q.SearchTerm)
            .WithErrorCode(CommonValidationCodes.SearchTermTooLong);
        new GetMemberOrchardsPagedQueryValidator().TestValidate(
                new GetMemberOrchardsPagedQuery(SearchTerm: new string('S', 100)))
            .ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(OrchardStatus.Active)]
    [TestCase(OrchardStatus.Inactive)]
    public void Validate_WhenKnownStatusProvided_AcceptsRequest(OrchardStatus status)
    {
        new GetMemberOrchardsPagedQueryValidator().TestValidate(new GetMemberOrchardsPagedQuery(Status: status))
            .ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenStatusUnknown_ReturnsStatusFieldCode()
    {
        new GetMemberOrchardsPagedQueryValidator().TestValidate(
                new GetMemberOrchardsPagedQuery(Status: (OrchardStatus)999))
            .ShouldHaveValidationErrorFor(q => q.Status)
            .WithErrorCode(MemberOrchardValidationCodes.StatusInvalidValue);
    }

    [Test]
    public async Task Handle_ForwardsFiltersAndCancellation_ReturnsPage()
    {
        var queries = new RecordingQueries();
        using var cancellation = new CancellationTokenSource();
        var query = new GetMemberOrchardsPagedQuery(2, 10, "Orchard", OrchardStatus.Inactive);

        var result = await new GetMemberOrchardsPagedQueryHandler(queries).Handle(query, cancellation.Token);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.SameAs(queries.Page));
        Assert.That(queries.Request, Is.EqualTo(query));
        Assert.That(queries.Cancellation, Is.EqualTo(cancellation.Token));
    }

    [Test]
    public void Handle_WhenCancelled_PropagatesCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var handler = new GetMemberOrchardsPagedQueryHandler(new RecordingQueries());
        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await handler.Handle(new GetMemberOrchardsPagedQuery(), cancellation.Token));
    }

    private sealed class RecordingQueries : IMemberOrchardQueries
    {
        public Task<PaginatedList<OwnedOrchardResponse>> GetOwnedPagedAsync(
            Guid ownerId, int pageNumber, int pageSize, string? searchTerm,
            CancellationToken ct = default) => throw new NotSupportedException();

        public PaginatedList<MemberOrchardDetailResponse> Page { get; } = new([], 0, 2, 10);
        public GetMemberOrchardsPagedQuery? Request { get; private set; }
        public CancellationToken Cancellation { get; private set; }

        public Task<PaginatedList<MemberOrchardResponse>> GetAvailableOrchardsPagedAsync(
            int pageNumber, int pageSize, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<MemberOrchardDetailResponse?> GetByIdAsync(Guid id, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<PaginatedList<MemberOrchardDetailResponse>> GetPagedListAsync(
            int pageNumber, int pageSize, string? searchTerm, OrchardStatus? status,
            CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            Request = new GetMemberOrchardsPagedQuery(pageNumber, pageSize, searchTerm, status);
            Cancellation = ct;
            return Task.FromResult(Page);
        }
    }
}
