using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.MemberOrchards;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Application.Features.MemberOrchards.Queries.GetOwnedOrchards;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.MemberOrchards;

[TestFixture]
public class GetOwnedOrchardsQueryTests
{
    [TestCase(0, 20)]
    [TestCase(1, 0)]
    [TestCase(1, 101)]
    [TestCase(int.MaxValue, 100)]
    public void Validate_WhenPaginationInvalid_RejectsRequest(int page, int size)
    {
        var result = new GetOwnedOrchardsQueryValidator().TestValidate(new GetOwnedOrchardsQuery(page, size));
        Assert.That(result.IsValid, Is.False);
    }

    [TestCase(1, 1)]
    [TestCase(1, 100)]
    [TestCase(21474837, 100)]
    public void Validate_WhenPaginationSupported_AcceptsRequest(int page, int size)
    {
        new GetOwnedOrchardsQueryValidator().TestValidate(new GetOwnedOrchardsQuery(page, size))
            .ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenSearchTooLong_ReturnsSearchCode()
    {
        new GetOwnedOrchardsQueryValidator().TestValidate(new GetOwnedOrchardsQuery(SearchTerm: new string('S', 101)))
            .ShouldHaveValidationErrorFor(q => q.SearchTerm)
            .WithErrorCode(CommonValidationCodes.SearchTermTooLong);
    }

    [Test]
    public async Task Handle_UsesAuthenticatedOwnerAndForwardsPagination_ReturnsPage()
    {
        var ownerId = Guid.NewGuid();
        var queries = new RecordingQueries();
        using var cancellation = new CancellationTokenSource();
        var result = await new GetOwnedOrchardsQueryHandler(queries, new FakeCurrentUser(ownerId))
            .Handle(new GetOwnedOrchardsQuery(3, 10, "Garden"), cancellation.Token);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.SameAs(queries.Page));
            Assert.That(queries.OwnerId, Is.EqualTo(ownerId));
            Assert.That(queries.Request, Is.EqualTo(new GetOwnedOrchardsQuery(3, 10, "Garden")));
            Assert.That(queries.Cancellation, Is.EqualTo(cancellation.Token));
        });
    }

    [Test]
    public void Handle_WhenCancelled_PropagatesCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var handler = new GetOwnedOrchardsQueryHandler(new RecordingQueries(), new FakeCurrentUser(Guid.NewGuid()));
        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await handler.Handle(new GetOwnedOrchardsQuery(), cancellation.Token));
    }

    private sealed class RecordingQueries : IMemberOrchardQueries
    {
        public PaginatedList<OwnedOrchardResponse> Page { get; } = new([], 0, 3, 10);
        public Guid OwnerId { get; private set; }
        public GetOwnedOrchardsQuery? Request { get; private set; }
        public CancellationToken Cancellation { get; private set; }

        public Task<PaginatedList<OwnedOrchardResponse>> GetOwnedPagedAsync(
            Guid ownerId, int pageNumber, int pageSize, string? searchTerm, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            OwnerId = ownerId;
            Request = new GetOwnedOrchardsQuery(pageNumber, pageSize, searchTerm);
            Cancellation = ct;
            return Task.FromResult(Page);
        }

        public Task<PaginatedList<MemberOrchardResponse>> GetAvailableOrchardsPagedAsync(
            int pageNumber, int pageSize, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<MemberOrchardDetailResponse?> GetByIdAsync(Guid id, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<PaginatedList<MemberOrchardDetailResponse>> GetPagedListAsync(
            int pageNumber, int pageSize, string? searchTerm, OrchardStatus? status, CancellationToken ct = default)
            => throw new NotSupportedException();
    }
}
