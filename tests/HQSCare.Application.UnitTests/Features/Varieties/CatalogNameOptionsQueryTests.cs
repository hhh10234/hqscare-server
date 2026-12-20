using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.FruitTypes;
using HQSCare.Application.Features.FruitTypes.Contracts;
using HQSCare.Application.Features.FruitTypes.Queries.GetFruitTypeNameOptions;
using HQSCare.Application.Features.Varieties;
using HQSCare.Application.Features.Varieties.Contracts;
using HQSCare.Application.Features.Varieties.Queries.GetVarietyNameOptions;
using HQSCare.Domain.Enums;
using NUnit.Framework;
using HQSCare.Application.Features.Varieties.Validation;

namespace HQSCare.Application.UnitTests.Features.Varieties;

[TestFixture]
public sealed class CatalogNameOptionsQueryTests
{
    [Test]
    public async Task HandleFruitType_ForwardsFiltersPagingAndCancellationToNameLookup()
    {
        var queries = new CatalogQueries();
        using var cancellation = new CancellationTokenSource();

        var result = await new GetFruitTypeNameOptionsQueryHandler(queries)
            .Handle(new GetFruitTypeNameOptionsQuery(2, 5, "Mango", MasterDataStatus.Active), cancellation.Token);

        (int, int, string?, MasterDataStatus?, CancellationToken) expected = (2, 5, "Mango", MasterDataStatus.Active, cancellation.Token);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(queries.FruitArguments, Is.EqualTo(expected));
            Assert.That(result.Value, Is.SameAs(queries.FruitOptions));
        });
    }

    [Test]
    public async Task HandleVariety_ForwardsParentFiltersPagingAndCancellationToNameLookup()
    {
        var queries = new CatalogQueries();
        var parent = Guid.NewGuid();
        using var cancellation = new CancellationTokenSource();

        var result = await new GetVarietyNameOptionsQueryHandler(queries)
            .Handle(new GetVarietyNameOptionsQuery(3, 4, "Sweet", MasterDataStatus.Inactive, parent), cancellation.Token);

        (int, int, string?, MasterDataStatus?, Guid?, CancellationToken) expected = (3, 4, "Sweet", MasterDataStatus.Inactive, parent, cancellation.Token);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(queries.VarietyArguments, Is.EqualTo(expected));
            Assert.That(result.Value, Is.SameAs(queries.VarietyOptions));
        });
    }

    [Test]
    public void ValidateFruitType_WhenPageOffsetOverflows_ReportsPageNumberError()
    {
        var result = new GetFruitTypeNameOptionsQueryValidator().TestValidate(new GetFruitTypeNameOptionsQuery(int.MaxValue, 2));

        result.ShouldHaveValidationErrorFor(x => x.PageNumber).WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [Test]
    public void ValidateVariety_AllowsOmittedParentButRejectsAnExplicitEmptyId()
    {
        var validator = new GetVarietyNameOptionsQueryValidator();

        validator.TestValidate(new GetVarietyNameOptionsQuery()).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new GetVarietyNameOptionsQuery(FruitTypeId: Guid.Empty))
            .ShouldHaveValidationErrorFor(x => x.FruitTypeId).WithErrorCode(VarietyValidationCodes.FruitTypeIdRequired);
    }

    private sealed class CatalogQueries : IFruitTypeQueries, IVarietyQueries
    {
        public (int, int, string?, MasterDataStatus?, CancellationToken) FruitArguments { get; private set; }
        public (int, int, string?, MasterDataStatus?, Guid?, CancellationToken) VarietyArguments { get; private set; }
        public PaginatedList<FruitTypeNameOptionResponse> FruitOptions { get; } = new([], 0, 2, 5);
        public PaginatedList<VarietyNameOptionResponse> VarietyOptions { get; } = new([], 0, 3, 4);

        Task<FruitTypeResponse?> IFruitTypeQueries.GetByIdAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        Task<VarietyResponse?> IVarietyQueries.GetByIdAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();

        public Task<PaginatedList<FruitTypeResponse>> GetPagedListAsync(
            int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<PaginatedList<VarietyResponse>> GetPagedListAsync(
            int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? fruitTypeId,
            CancellationToken ct = default) => throw new NotSupportedException();

        public Task<PaginatedList<FruitTypeNameOptionResponse>> GetNameOptionsAsync(
            int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, CancellationToken ct)
        {
            FruitArguments = (pageNumber, pageSize, searchTerm, status, ct);
            return Task.FromResult(FruitOptions);
        }

        public Task<PaginatedList<VarietyNameOptionResponse>> GetNameOptionsAsync(
            int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? fruitTypeId, CancellationToken ct)
        {
            VarietyArguments = (pageNumber, pageSize, searchTerm, status, fruitTypeId, ct);
            return Task.FromResult(VarietyOptions);
        }
    }
}
