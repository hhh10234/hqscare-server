using FluentValidation.TestHelper;
using HQSCare.Application.Features.OrchardMap.Queries.GetOrchardMap;
using NUnit.Framework;
using HQSCare.Application.Features.OrchardMap.Common;
using HQSCare.Application.Features.OrchardMap.Validation;

namespace HQSCare.Application.UnitTests.Features.OrchardMap;

[TestFixture]
public class GetOrchardMapQueryValidatorTests
{
    private GetOrchardMapQueryValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetOrchardMapQueryValidator();
    }

    private static GetOrchardMapQuery NoFilters() => new(null, null, null, null, null);
    private static GetOrchardMapQuery WithArea() => new(null, 106.1, 10.1, 106.4, 10.4);

    [Test]
    public void Validate_WhenNoFilters_ShouldNotHaveAnyValidationErrors()
    {
        var result = _validator.TestValidate(NoFilters());

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenLayersIsEmpty_ShouldNotHaveAnyValidationErrors()
    {
        var result = _validator.TestValidate(NoFilters() with { Layers = [] });

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenLayersAreSupported_ShouldNotHaveAnyValidationErrors()
    {
        var result = _validator.TestValidate(NoFilters() with { Layers = [OrchardMapLayer.Zones, OrchardMapLayer.Positions] });

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenLayerIsUndefined_ShouldHaveLayersInvalidValueError()
    {
        var result = _validator.TestValidate(NoFilters() with { Layers = [(OrchardMapLayer)99] });

        result.ShouldHaveValidationErrorFor("Layers[0]")
            .WithErrorCode(OrchardMapValidationCodes.LayersInvalidValue);
    }

    [Test]
    public void Validate_WhenAreaIsComplete_ShouldNotHaveAnyValidationErrors()
    {
        var result = _validator.TestValidate(WithArea());

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenOnlyMinLongitudeProvided_ShouldHaveRequiredErrorsForOtherBounds()
    {
        var result = _validator.TestValidate(NoFilters() with { MinLongitude = 106.1 });

        result.ShouldHaveValidationErrorFor(x => x.MinLatitude)
            .WithErrorCode(OrchardMapValidationCodes.MinLatitudeRequired);
        result.ShouldHaveValidationErrorFor(x => x.MaxLongitude)
            .WithErrorCode(OrchardMapValidationCodes.MaxLongitudeRequired);
        result.ShouldHaveValidationErrorFor(x => x.MaxLatitude)
            .WithErrorCode(OrchardMapValidationCodes.MaxLatitudeRequired);
        result.ShouldNotHaveValidationErrorFor(x => x.MinLongitude);
    }

    [Test]
    public void Validate_WhenMinLongitudeBelowRange_ShouldHaveMinLongitudeOutOfRangeError()
    {
        var result = _validator.TestValidate(WithArea() with { MinLongitude = -181 });

        result.ShouldHaveValidationErrorFor(x => x.MinLongitude)
            .WithErrorCode(OrchardMapValidationCodes.MinLongitudeOutOfRange);
    }

    [Test]
    public void Validate_WhenMinLatitudeBelowRange_ShouldHaveMinLatitudeOutOfRangeError()
    {
        var result = _validator.TestValidate(WithArea() with { MinLatitude = -91 });

        result.ShouldHaveValidationErrorFor(x => x.MinLatitude)
            .WithErrorCode(OrchardMapValidationCodes.MinLatitudeOutOfRange);
    }

    [Test]
    public void Validate_WhenMaxLatitudeAboveRange_ShouldHaveMaxLatitudeOutOfRangeError()
    {
        var result = _validator.TestValidate(WithArea() with { MaxLatitude = 91 });

        result.ShouldHaveValidationErrorFor(x => x.MaxLatitude)
            .WithErrorCode(OrchardMapValidationCodes.MaxLatitudeOutOfRange);
    }

    [Test]
    public void Validate_WhenMaxLongitudeAboveRange_ShouldHaveMaxLongitudeOutOfRangeError()
    {
        var result = _validator.TestValidate(WithArea() with { MaxLongitude = 181 });

        result.ShouldHaveValidationErrorFor(x => x.MaxLongitude)
            .WithErrorCode(OrchardMapValidationCodes.MaxLongitudeOutOfRange);
    }

    [Test]
    public void Validate_WhenMaxLongitudeEqualsMinLongitude_ShouldHaveMaxLongitudeOutOfRangeError()
    {
        var result = _validator.TestValidate(WithArea() with { MaxLongitude = 106.1 });

        result.ShouldHaveValidationErrorFor(x => x.MaxLongitude)
            .WithErrorCode(OrchardMapValidationCodes.MaxLongitudeOutOfRange);
    }

    [Test]
    public void Validate_WhenMaxLatitudeLessThanMinLatitude_ShouldHaveMaxLatitudeOutOfRangeError()
    {
        var result = _validator.TestValidate(WithArea() with { MaxLatitude = 10.0 });

        result.ShouldHaveValidationErrorFor(x => x.MaxLatitude)
            .WithErrorCode(OrchardMapValidationCodes.MaxLatitudeOutOfRange);
    }

    [Test]
    public void Validate_WhenAreaUsesBoundaryValues_ShouldNotHaveAnyValidationErrors()
    {
        var result = _validator.TestValidate(new GetOrchardMapQuery(null, -180, -90, 180, 90));

        result.ShouldNotHaveAnyValidationErrors();
    }
}
