using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputProducts;
using HQSCare.Application.Features.InputProducts.DTOs;
using HQSCare.Application.Features.InputProducts.Queries.GetInputProductById;
using HQSCare.Application.Features.InputProducts.Queries.GetInputProductsPaged;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InputProducts;

[TestFixture]
public class InputProductQueryTests
{
    [Test]
    public void DefaultQuery_ShouldBeValid()
    {
        new GetInputProductsPagedQueryValidator().TestValidate(new GetInputProductsPagedQuery())
            .ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(0, 20)]
    [TestCase(-1, 20)]
    [TestCase(1, 0)]
    [TestCase(1, 101)]
    [TestCase(int.MaxValue, 100)]
    public void InvalidPagination_ShouldBeRejected(int pageNumber, int pageSize)
    {
        var result = new GetInputProductsPagedQueryValidator().TestValidate(
            new GetInputProductsPagedQuery(pageNumber, pageSize));
        Assert.That(result.IsValid, Is.False);
        Assert.That(result.Errors.Select(e => e.ErrorCode),
            Has.Some.EqualTo(pageNumber < 1 || pageNumber == int.MaxValue
                ? CommonValidationCodes.PageNumberOutOfRange : CommonValidationCodes.PageSizeOutOfRange));
    }

    [Test]
    public void InvalidFilters_ShouldReturnFieldCodes()
    {
        var result = new GetInputProductsPagedQueryValidator().TestValidate(new GetInputProductsPagedQuery(
            SearchTerm: new string('s', 101), Status: (MasterDataStatus)99, Category: new string('c', 51)));
        result.ShouldHaveValidationErrorFor(x => x.SearchTerm).WithErrorCode(CommonValidationCodes.SearchTermTooLong);
        result.ShouldHaveValidationErrorFor(x => x.Status).WithErrorCode(InputProductValidationCodes.StatusInvalidValue);
        result.ShouldHaveValidationErrorFor(x => x.Category).WithErrorCode(InputProductValidationCodes.CategoryTooLong);
    }

    [Test]
    public void EmptyId_ShouldReturnIdRequired()
    {
        new GetInputProductByIdQueryValidator().TestValidate(new GetInputProductByIdQuery(Guid.Empty))
            .ShouldHaveValidationErrorFor(x => x.Id).WithErrorCode(InputProductValidationCodes.IdRequired);
    }

    [Test]
    public async Task MissingProduct_ShouldReturnCatalogNotFound()
    {
        var queries = new RecordingQueries();
        var id = Guid.NewGuid();
        using var cancellation = new CancellationTokenSource();
        var result = await new GetInputProductByIdQueryHandler(queries)
            .Handle(new GetInputProductByIdQuery(id), cancellation.Token);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InputProductErrors.NotFoundCode));
            Assert.That(queries.RequestedId, Is.EqualTo(id));
            Assert.That(queries.Token, Is.EqualTo(cancellation.Token));
        });
    }

    [Test]
    public async Task ExistingProduct_ShouldReturnDto()
    {
        var product = new InputProductDto(Guid.NewGuid(), "NPK", "Fertilizer", "Bag", null, null, null, MasterDataStatus.Active);
        var queries = new RecordingQueries { Product = product };
        var result = await new GetInputProductByIdQueryHandler(queries)
            .Handle(new GetInputProductByIdQuery(product.Id), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.EqualTo(product));
    }

    [Test]
    public async Task List_ShouldForwardFiltersPaginationAndCancellation()
    {
        var queries = new RecordingQueries();
        var query = new GetInputProductsPagedQuery(2, 5, "NPK", MasterDataStatus.Inactive, "Fertilizer");
        using var cancellation = new CancellationTokenSource();
        var result = await new GetInputProductsPagedQueryHandler(queries).Handle(query, cancellation.Token);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(queries.Request, Is.EqualTo(query));
            Assert.That(queries.Token, Is.EqualTo(cancellation.Token));
            Assert.That(result.Value.Metadata.PageNumber, Is.EqualTo(2));
        });
    }

    private sealed class RecordingQueries : IInputProductQueries
    {
        public InputProductDto? Product { get; init; }
        public Guid RequestedId { get; private set; }
        public CancellationToken Token { get; private set; }
        public GetInputProductsPagedQuery? Request { get; private set; }

        public Task<InputProductDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            RequestedId = id;
            Token = ct;
            return Task.FromResult(Product);
        }

        public Task<PaginatedList<InputProductDto>> GetPagedListAsync(
            int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status,
            string? category, CancellationToken ct = default)
        {
            Request = new GetInputProductsPagedQuery(pageNumber, pageSize, searchTerm, status, category);
            Token = ct;
            return Task.FromResult(new PaginatedList<InputProductDto>([], 0, pageNumber, pageSize));
        }
    }
}
