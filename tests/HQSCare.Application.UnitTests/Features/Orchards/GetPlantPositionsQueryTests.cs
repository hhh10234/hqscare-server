using FluentValidation.TestHelper;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Application.Features.Orchards.Queries.GetPlantPositions;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using NUnit.Framework;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public class GetPlantPositionsQueryTests
{
    [Test]
    public void Validator_WhenValidQuery_ShouldPass()
    {
        var validator = new GetPlantPositionsQueryValidator();
        var query = new GetPlantPositionsQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var result = validator.TestValidate(query);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validator_WhenOrchardIdEmpty_ShouldFail()
    {
        var validator = new GetPlantPositionsQueryValidator();
        var query = new GetPlantPositionsQuery(Guid.Empty, Guid.NewGuid(), Guid.NewGuid());
        var result = validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(PlantPositionValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void Validator_WhenZoneIdEmpty_ShouldFail()
    {
        var validator = new GetPlantPositionsQueryValidator();
        var query = new GetPlantPositionsQuery(Guid.NewGuid(), Guid.Empty, Guid.NewGuid());
        var result = validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.ZoneId)
            .WithErrorCode(PlantPositionValidationCodes.ZoneIdRequired);
    }

    [Test]
    public void Validator_WhenRowIdEmpty_ShouldFail()
    {
        var validator = new GetPlantPositionsQueryValidator();
        var query = new GetPlantPositionsQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty);
        var result = validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.RowId)
            .WithErrorCode(PlantPositionValidationCodes.RowIdRequired);
    }

    [Test]
    public async Task Handler_WhenQueriesReturnsFailure_ShouldPropagateFailure()
    {
        var queries = new FakePlantPositionQueries
        {
            PositionsListResult = Result.Failure<PlantPositionListResponse>(MemberOrchardErrors.NotFound(Guid.NewGuid()))
        };
        var handler = new GetPlantPositionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));
        var query = new GetPlantPositionsQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
    }

    [Test]
    public async Task Handler_WhenRowCountExceedsBudget_ShouldReturnResourceBudgetExceeded()
    {
        var response = new PlantPositionListResponse(
            Guid.NewGuid(),
            2001,
            []);

        var queries = new FakePlantPositionQueries
        {
            PositionsListResult = Result.Success(response)
        };
        var handler = new GetPlantPositionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));
        var query = new GetPlantPositionsQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded));
    }

    [Test]
    public async Task Handler_WhenSuccessful_ShouldReturnPositionsListResponse()
    {
        var response = new PlantPositionListResponse(
            Guid.NewGuid(),
            5,
            []);

        var queries = new FakePlantPositionQueries
        {
            PositionsListResult = Result.Success(response)
        };
        var handler = new GetPlantPositionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));
        var query = new GetPlantPositionsQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.RowCount, Is.EqualTo(5));
    }

    [Test]
    public void Handler_WhenCancellationRequested_ThrowsOperationCanceledException()
    {
        var queries = new FakePlantPositionQueries();
        var handler = new GetPlantPositionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));
        var query = new GetPlantPositionsQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await handler.Handle(query, cts.Token));
    }
}
