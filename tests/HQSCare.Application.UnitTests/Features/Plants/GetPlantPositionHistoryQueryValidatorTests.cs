using FluentValidation.TestHelper;
using HQSCare.Application.Features.Plants.Queries.GetPlantPositionHistory;
using NUnit.Framework;
using HQSCare.Application.Features.Plants.Validation;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public class GetPlantPositionHistoryQueryValidatorTests
{
    private GetPlantPositionHistoryQueryValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetPlantPositionHistoryQueryValidator();
    }

    [Test]
    public void Validate_WithPositionId_IsValid()
    {
        var query = new GetPlantPositionHistoryQuery(Guid.NewGuid());

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WithEmptyPositionId_ReturnsPlantPositionIdRequired()
    {
        var query = new GetPlantPositionHistoryQuery(Guid.Empty);

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PositionId)
            .WithErrorCode(PlantValidationCodes.PlantPositionIdRequired);
        Assert.That(result.Errors, Has.Count.EqualTo(1));
    }
}

