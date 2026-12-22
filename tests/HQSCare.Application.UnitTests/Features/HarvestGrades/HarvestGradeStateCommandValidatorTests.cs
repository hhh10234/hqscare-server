using FluentValidation.TestHelper;
using HQSCare.Application.Features.HarvestGrades.Commands.DeleteHarvestGrade;
using HQSCare.Application.Features.HarvestGrades.Commands.RetireHarvestGrade;
using HQSCare.Application.Features.HarvestGrades.Commands.UpdateHarvestGrade;
using HQSCare.Domain.Entities;
using NUnit.Framework;
using HQSCare.Application.Features.HarvestGrades.Validation;

namespace HQSCare.Application.UnitTests.Features.HarvestGrades;

[TestFixture]
public class HarvestGradeStateCommandValidatorTests
{
    private UpdateHarvestGradeCommandValidator _updateValidator = null!;
    private RetireHarvestGradeCommandValidator _retireValidator = null!;
    private DeleteHarvestGradeCommandValidator _deleteValidator = null!;

    [SetUp]
    public void SetUp()
    {
        _updateValidator = new UpdateHarvestGradeCommandValidator();
        _retireValidator = new RetireHarvestGradeCommandValidator();
        _deleteValidator = new DeleteHarvestGradeCommandValidator();
    }

    private static UpdateHarvestGradeCommand CreateValidUpdateCommand() =>
        new(
            OrchardId: Guid.NewGuid(),
            VarietyId: Guid.NewGuid(),
            GradeId: Guid.NewGuid(),
            GradeName: "Grade A",
            GradeOrder: 1,
            Description: "Export quality",
            RowVersion: new byte[8]);

    private static RetireHarvestGradeCommand CreateValidRetireCommand() =>
        new(
            OrchardId: Guid.NewGuid(),
            VarietyId: Guid.NewGuid(),
            GradeId: Guid.NewGuid(),
            RowVersion: new byte[8]);

    private static DeleteHarvestGradeCommand CreateValidDeleteCommand() =>
        new(
            OrchardId: Guid.NewGuid(),
            VarietyId: Guid.NewGuid(),
            GradeId: Guid.NewGuid(),
            RowVersion: Convert.ToBase64String(new byte[8]));

    [Test]
    public void UpdateValidator_ValidCommand_HasNoErrors()
    {
        var command = CreateValidUpdateCommand();
        var result = _updateValidator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void UpdateValidator_EmptyIds_HaveRequiredCodes()
    {
        var emptyOrchard = CreateValidUpdateCommand() with { OrchardId = Guid.Empty };
        _updateValidator.TestValidate(emptyOrchard)
            .ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(HarvestGradeValidationCodes.OrchardIdRequired);

        var emptyVariety = CreateValidUpdateCommand() with { VarietyId = Guid.Empty };
        _updateValidator.TestValidate(emptyVariety)
            .ShouldHaveValidationErrorFor(x => x.VarietyId)
            .WithErrorCode(HarvestGradeValidationCodes.VarietyIdRequired);

        var emptyGrade = CreateValidUpdateCommand() with { GradeId = Guid.Empty };
        _updateValidator.TestValidate(emptyGrade)
            .ShouldHaveValidationErrorFor(x => x.GradeId)
            .WithErrorCode(HarvestGradeValidationCodes.IdRequired);
    }

    [Test]
    public void UpdateValidator_InvalidFields_HaveFieldCodes()
    {
        var emptyName = CreateValidUpdateCommand() with { GradeName = "" };
        var emptyNameResult = _updateValidator.TestValidate(emptyName);
        emptyNameResult.ShouldHaveValidationErrorFor(x => x.GradeName)
            .WithErrorCode(HarvestGradeValidationCodes.GradeNameRequired);
        Assert.That(emptyNameResult.Errors.Select(e => e.ErrorCode), Does.Not.Contain(HarvestGradeValidationCodes.GradeNameTooLong));

        var tooLongName = CreateValidUpdateCommand() with { GradeName = new string('a', HarvestGrade.MaxGradeNameLength + 1) };
        _updateValidator.TestValidate(tooLongName)
            .ShouldHaveValidationErrorFor(x => x.GradeName)
            .WithErrorCode(HarvestGradeValidationCodes.GradeNameTooLong);

        var missingOrder = CreateValidUpdateCommand() with { GradeOrder = null };
        var missingOrderResult = _updateValidator.TestValidate(missingOrder);
        missingOrderResult.ShouldHaveValidationErrorFor(x => x.GradeOrder)
            .WithErrorCode(HarvestGradeValidationCodes.GradeOrderRequired);
        Assert.That(missingOrderResult.Errors.Select(e => e.ErrorCode), Does.Not.Contain(HarvestGradeValidationCodes.GradeOrderOutOfRange));

        var outOfRangeOrderZero = CreateValidUpdateCommand() with { GradeOrder = 0 };
        _updateValidator.TestValidate(outOfRangeOrderZero)
            .ShouldHaveValidationErrorFor(x => x.GradeOrder)
            .WithErrorCode(HarvestGradeValidationCodes.GradeOrderOutOfRange);

        var outOfRangeOrder1001 = CreateValidUpdateCommand() with { GradeOrder = 1001 };
        _updateValidator.TestValidate(outOfRangeOrder1001)
            .ShouldHaveValidationErrorFor(x => x.GradeOrder)
            .WithErrorCode(HarvestGradeValidationCodes.GradeOrderOutOfRange);

        var tooLongDesc = CreateValidUpdateCommand() with { Description = new string('d', HarvestGrade.MaxDescriptionLength + 1) };
        _updateValidator.TestValidate(tooLongDesc)
            .ShouldHaveValidationErrorFor(x => x.Description)
            .WithErrorCode(HarvestGradeValidationCodes.DescriptionTooLong);
    }

    private static readonly byte[]?[] MissingRowVersions = [null, []];

    [TestCaseSource(nameof(MissingRowVersions))]
    public void UpdateValidator_MissingRowVersion_HasRowVersionRequired(byte[]? rowVersion)
    {
        var command = CreateValidUpdateCommand() with { RowVersion = rowVersion };
        var result = _updateValidator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(HarvestGradeValidationCodes.RowVersionRequired);
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Not.Contain(HarvestGradeValidationCodes.RowVersionInvalidFormat));
    }

    [TestCase(7)]
    [TestCase(9)]
    public void UpdateValidator_WrongLengthRowVersion_HasRowVersionInvalidFormat(int length)
    {
        var command = CreateValidUpdateCommand() with { RowVersion = new byte[length] };
        var result = _updateValidator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(HarvestGradeValidationCodes.RowVersionInvalidFormat);
    }

    [Test]
    public void RetireValidator_ValidCommand_HasNoErrors()
    {
        var command = CreateValidRetireCommand();
        var result = _retireValidator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void RetireValidator_EmptyIds_HaveRequiredCodes()
    {
        var emptyOrchard = CreateValidRetireCommand() with { OrchardId = Guid.Empty };
        _retireValidator.TestValidate(emptyOrchard)
            .ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(HarvestGradeValidationCodes.OrchardIdRequired);

        var emptyVariety = CreateValidRetireCommand() with { VarietyId = Guid.Empty };
        _retireValidator.TestValidate(emptyVariety)
            .ShouldHaveValidationErrorFor(x => x.VarietyId)
            .WithErrorCode(HarvestGradeValidationCodes.VarietyIdRequired);

        var emptyGrade = CreateValidRetireCommand() with { GradeId = Guid.Empty };
        _retireValidator.TestValidate(emptyGrade)
            .ShouldHaveValidationErrorFor(x => x.GradeId)
            .WithErrorCode(HarvestGradeValidationCodes.IdRequired);
    }

    [Test]
    public void RetireValidator_MissingOrWrongLengthRowVersion_HasRowVersionCodes()
    {
        var nullVersion = CreateValidRetireCommand() with { RowVersion = null };
        var nullResult = _retireValidator.TestValidate(nullVersion);
        nullResult.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(HarvestGradeValidationCodes.RowVersionRequired);

        var emptyVersion = CreateValidRetireCommand() with { RowVersion = [] };
        var emptyResult = _retireValidator.TestValidate(emptyVersion);
        emptyResult.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(HarvestGradeValidationCodes.RowVersionRequired);

        var sevenBytes = CreateValidRetireCommand() with { RowVersion = new byte[7] };
        var sevenBytesResult = _retireValidator.TestValidate(sevenBytes);
        sevenBytesResult.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(HarvestGradeValidationCodes.RowVersionInvalidFormat);

        var nineBytes = CreateValidRetireCommand() with { RowVersion = new byte[9] };
        var nineBytesResult = _retireValidator.TestValidate(nineBytes);
        nineBytesResult.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(HarvestGradeValidationCodes.RowVersionInvalidFormat);
    }

    [Test]
    public void DeleteValidator_ValidCommand_HasNoErrors()
    {
        var command = CreateValidDeleteCommand();
        var result = _deleteValidator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void DeleteValidator_EmptyIds_HaveRequiredCodes()
    {
        var emptyOrchard = CreateValidDeleteCommand() with { OrchardId = Guid.Empty };
        _deleteValidator.TestValidate(emptyOrchard)
            .ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(HarvestGradeValidationCodes.OrchardIdRequired);

        var emptyVariety = CreateValidDeleteCommand() with { VarietyId = Guid.Empty };
        _deleteValidator.TestValidate(emptyVariety)
            .ShouldHaveValidationErrorFor(x => x.VarietyId)
            .WithErrorCode(HarvestGradeValidationCodes.VarietyIdRequired);

        var emptyGrade = CreateValidDeleteCommand() with { GradeId = Guid.Empty };
        _deleteValidator.TestValidate(emptyGrade)
            .ShouldHaveValidationErrorFor(x => x.GradeId)
            .WithErrorCode(HarvestGradeValidationCodes.IdRequired);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void DeleteValidator_MissingRowVersion_HasRowVersionRequired(string? rowVersion)
    {
        var command = CreateValidDeleteCommand() with { RowVersion = rowVersion };
        var result = _deleteValidator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(HarvestGradeValidationCodes.RowVersionRequired);
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Not.Contain(HarvestGradeValidationCodes.RowVersionInvalidFormat));
    }

    [TestCase("not-base64")]
    [TestCase("AQIDBAUG")]
    public void DeleteValidator_MalformedRowVersion_HasRowVersionInvalidFormat(string rowVersion)
    {
        var command = CreateValidDeleteCommand() with { RowVersion = rowVersion };
        var result = _deleteValidator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(HarvestGradeValidationCodes.RowVersionInvalidFormat);
    }
}
