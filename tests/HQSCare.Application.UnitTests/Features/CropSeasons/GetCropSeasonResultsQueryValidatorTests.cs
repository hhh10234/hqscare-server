using FluentValidation.TestHelper;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonResults;
using NUnit.Framework;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.UnitTests.Features.CropSeasons;

[TestFixture]
public class GetCropSeasonResultsQueryValidatorTests
{
    private GetCropSeasonResultsQueryValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetCropSeasonResultsQueryValidator();
    }

    [Test]
    public void Validate_EmptyCropSeasonId_ShouldReturnCropSeasonIdRequired()
    {
        var query = new GetCropSeasonResultsQuery(Guid.Empty);
        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.CropSeasonId)
            .WithErrorCode(CropSeasonValidationCodes.IdRequired);
    }

    [Test]
    public void Validate_ValidCropSeasonId_ShouldPass()
    {
        var query = new GetCropSeasonResultsQuery(Guid.NewGuid());
        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }
}
