using FluentValidation.TestHelper;
using HQSCare.Application.Features.Plants.Queries.GetPlantDetail;
using NUnit.Framework;
using HQSCare.Application.Features.Plants.Validation;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public class GetPlantDetailQueryValidatorTests
{
    private GetPlantDetailQueryValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetPlantDetailQueryValidator();
    }

    [Test]
    public void Validate_WithPlantId_IsValid()
    {
        var query = new GetPlantDetailQuery(Guid.NewGuid());

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WithEmptyId_ReturnsIdRequired()
    {
        var query = new GetPlantDetailQuery(Guid.Empty);

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(PlantValidationCodes.IdRequired);
        Assert.That(result.Errors, Has.Count.EqualTo(1));
    }
}

