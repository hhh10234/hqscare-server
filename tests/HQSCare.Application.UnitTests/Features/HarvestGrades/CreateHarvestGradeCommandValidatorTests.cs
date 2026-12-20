using FluentValidation.TestHelper;
using HQSCare.Application.Features.HarvestGrades.Commands.CreateHarvestGrade;
using HQSCare.Domain.Entities;
using NUnit.Framework;
using HQSCare.Application.Features.HarvestGrades.Validation;

namespace HQSCare.Application.UnitTests.Features.HarvestGrades;

[TestFixture]
public class CreateHarvestGradeCommandValidatorTests
{
    private CreateHarvestGradeCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new CreateHarvestGradeCommandValidator();
    }

    private static CreateHarvestGradeCommand CreateValidCommand() =>
        new(
            OrchardId: Guid.NewGuid(),
            VarietyId: Guid.NewGuid(),
            GradeName: "Grade A",
            GradeOrder: 1,
            Description: "Export quality");

    [Test]
    public void Validate_ValidCommand_HasNoErrors()
    {
        var command = CreateValidCommand();
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_BoundaryValues_HasNoErrors()
    {
        var gradeName50 = CreateValidCommand() with { GradeName = new string('a', HarvestGrade.MaxGradeNameLength) };
        _validator.TestValidate(gradeName50).ShouldNotHaveAnyValidationErrors();

        var gradeName50Whitespace = CreateValidCommand() with { GradeName = "   " + new string('a', HarvestGrade.MaxGradeNameLength) + "   " };
        _validator.TestValidate(gradeName50Whitespace).ShouldNotHaveAnyValidationErrors();

        var minOrder = CreateValidCommand() with { GradeOrder = CreateHarvestGradeCommandValidator.MinGradeOrder };
        _validator.TestValidate(minOrder).ShouldNotHaveAnyValidationErrors();

        var maxOrder = CreateValidCommand() with { GradeOrder = CreateHarvestGradeCommandValidator.MaxGradeOrder };
        _validator.TestValidate(maxOrder).ShouldNotHaveAnyValidationErrors();

        var desc500 = CreateValidCommand() with { Description = new string('a', HarvestGrade.MaxDescriptionLength) };
        _validator.TestValidate(desc500).ShouldNotHaveAnyValidationErrors();

        var descNull = CreateValidCommand() with { Description = null };
        _validator.TestValidate(descNull).ShouldNotHaveAnyValidationErrors();

        var descWhitespace = CreateValidCommand() with { Description = "   " };
        _validator.TestValidate(descWhitespace).ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_EmptyOrchardId_HasOrchardIdRequired()
    {
        var command = CreateValidCommand() with { OrchardId = Guid.Empty };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(HarvestGradeValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void Validate_EmptyVarietyId_HasVarietyIdRequired()
    {
        var command = CreateValidCommand() with { VarietyId = Guid.Empty };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.VarietyId)
            .WithErrorCode(HarvestGradeValidationCodes.VarietyIdRequired);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_MissingGradeName_HasGradeNameRequired(string? gradeName)
    {
        var command = CreateValidCommand() with { GradeName = gradeName };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.GradeName)
            .WithErrorCode(HarvestGradeValidationCodes.GradeNameRequired);
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Not.Contain(HarvestGradeValidationCodes.GradeNameTooLong));
    }

    [Test]
    public void Validate_GradeNameTooLong_HasGradeNameTooLong()
    {
        var command = CreateValidCommand() with { GradeName = new string('a', HarvestGrade.MaxGradeNameLength + 1) };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.GradeName)
            .WithErrorCode(HarvestGradeValidationCodes.GradeNameTooLong);
    }

    [Test]
    public void Validate_MissingGradeOrder_HasGradeOrderRequired()
    {
        var command = CreateValidCommand() with { GradeOrder = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.GradeOrder)
            .WithErrorCode(HarvestGradeValidationCodes.GradeOrderRequired);
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Not.Contain(HarvestGradeValidationCodes.GradeOrderOutOfRange));
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(1001)]
    public void Validate_GradeOrderOutOfRange_HasGradeOrderOutOfRange(int invalidOrder)
    {
        var command = CreateValidCommand() with { GradeOrder = invalidOrder };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.GradeOrder)
            .WithErrorCode(HarvestGradeValidationCodes.GradeOrderOutOfRange);
    }

    [Test]
    public void Validate_DescriptionTooLong_HasDescriptionTooLong()
    {
        var command = CreateValidCommand() with { Description = new string('a', HarvestGrade.MaxDescriptionLength + 1) };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Description)
            .WithErrorCode(HarvestGradeValidationCodes.DescriptionTooLong);
    }
}
