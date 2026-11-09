using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Commands.UpdateCareTaskNotes;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks;

[TestFixture]
public class UpdateCareTaskNotesCommandValidatorTests
{
    private static readonly string ValidRowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
    private UpdateCareTaskNotesCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new UpdateCareTaskNotesCommandValidator();
    }

    [Test]
    public void WhenCommandIsValid_ShouldPassValidation()
    {
        var command = new UpdateCareTaskNotesCommand(
            Guid.NewGuid(),
            Notes: "Updated notes",
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void WhenIdIsEmpty_ShouldFailWithIdRequired()
    {
        var command = new UpdateCareTaskNotesCommand(
            Guid.Empty,
            Notes: null,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(CareTaskValidationCodes.IdRequired);
    }

    [Test]
    public void WhenRowVersionIsEmpty_ShouldFailWithRowVersionRequired()
    {
        var command = new UpdateCareTaskNotesCommand(
            Guid.NewGuid(),
            Notes: null,
            RowVersion: string.Empty);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired);
    }

    [TestCase("invalid-base64")]
    [TestCase("AAAA")] // 3 bytes
    public void WhenRowVersionIsInvalid_ShouldFailWithRowVersionInvalid(string invalidRowVersion)
    {
        var command = new UpdateCareTaskNotesCommand(
            Guid.NewGuid(),
            Notes: null,
            RowVersion: invalidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalid);
    }

    [Test]
    public void WhenNotesTooLong_ShouldFailWithNotesTooLong()
    {
        var command = new UpdateCareTaskNotesCommand(
            Guid.NewGuid(),
            Notes: new string('a', 1001),
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Notes)
            .WithErrorCode(CareTaskValidationCodes.NotesTooLong);
    }
}
