using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Commands.CompleteCareTask;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks.Commands;

[TestFixture]
public class CompleteCareTaskCommandValidatorTests
{
    private static readonly string ValidRowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
    private CompleteCareTaskCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new CompleteCareTaskCommandValidator();
    }

    [Test]
    public void Validate_WhenCommandIsValid_ShouldPassValidation()
    {
        // UT-EXV-010: 1 valid Photo ID, CompletionNotes = "Valid note", 8-byte Base64 RowVersion passes validation
        var command = new CompleteCareTaskCommand(
            Guid.NewGuid(),
            [Guid.NewGuid()],
            "Valid completion note",
            ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenCommandIsValidWithoutNotes_ShouldPassValidation()
    {
        var command = new CompleteCareTaskCommand(
            Guid.NewGuid(),
            [Guid.NewGuid(), Guid.NewGuid()],
            null,
            ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenNotesIsExactly500Characters_ShouldPassValidation()
    {
        var command = new CompleteCareTaskCommand(
            Guid.NewGuid(),
            [Guid.NewGuid()],
            new string('A', 500),
            ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenIdIsEmpty_ShouldFailWithIdRequired()
    {
        var command = new CompleteCareTaskCommand(
            Guid.Empty,
            [Guid.NewGuid()],
            "Valid note",
            ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(CareTaskValidationCodes.IdRequired);
    }

    [Test]
    public void Validate_WhenPhotoAttachmentIdsIsNull_ShouldFailWithPhotoAttachmentIdsRequired()
    {
        // UT-EXV-007: PhotoAttachmentIds = null fails validation with CareTask.PhotoAttachmentIds.Required per SPEC §3.1 ACT-02, ERR-04
        var command = new CompleteCareTaskCommand(
            Guid.NewGuid(),
            null!,
            "Valid note",
            ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.PhotoAttachmentIds)
            .WithErrorCode(CareTaskValidationCodes.PhotoAttachmentIdsRequired);
    }

    [Test]
    public void Validate_WhenPhotoAttachmentIdsIsEmpty_ShouldFailWithPhotoAttachmentIdsRequired()
    {
        // UT-EXV-007: PhotoAttachmentIds = [] fails validation with CareTask.PhotoAttachmentIds.Required per SPEC §3.1 ACT-02, ERR-04
        var command = new CompleteCareTaskCommand(
            Guid.NewGuid(),
            [],
            "Valid note",
            ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.PhotoAttachmentIds)
            .WithErrorCode(CareTaskValidationCodes.PhotoAttachmentIdsRequired);
    }

    [Test]
    public void Validate_WhenPhotoAttachmentIdsContainsEmptyGuid_ShouldFailWithPhotoAttachmentIdsRequired()
    {
        // SPEC §3.3 ERR-04: PhotoAttachmentIds containing Guid.Empty fails with CareTask.PhotoAttachmentIds.Required
        var command = new CompleteCareTaskCommand(
            Guid.NewGuid(),
            [Guid.NewGuid(), Guid.Empty],
            "Valid note",
            ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.PhotoAttachmentIds)
            .WithErrorCode(CareTaskValidationCodes.PhotoAttachmentIdsRequired);
    }

    [Test]
    public void Validate_WhenPhotoAttachmentIdsExceedsTenItems_ShouldFailWithPhotoAttachmentIdsExceedsLimit()
    {
        // UT-EXV-008: PhotoAttachmentIds containing 11 GUIDs fails validation with CareTask.PhotoAttachmentIds.ExceedsLimit per SPEC §3.1 ACT-02, ERR-04
        var elevenPhotos = Enumerable.Range(0, 11).Select(_ => Guid.NewGuid()).ToArray();
        var command = new CompleteCareTaskCommand(
            Guid.NewGuid(),
            elevenPhotos,
            "Valid note",
            ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.PhotoAttachmentIds)
            .WithErrorCode(CareTaskValidationCodes.PhotoAttachmentIdsExceedsLimit);
    }

    [Test]
    public void Validate_WhenCompletionNotesExceeds500Characters_ShouldFailWithCompletionNotesMaxLength()
    {
        // UT-EXV-009: CompletionNotes with 501 characters fails validation with CareTask.CompletionNotes.MaxLength per SPEC §3.3 ERR-05
        var command = new CompleteCareTaskCommand(
            Guid.NewGuid(),
            [Guid.NewGuid()],
            new string('A', 501),
            ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.CompletionNotes)
            .WithErrorCode(CareTaskValidationCodes.CompletionNotesMaxLength);
    }

    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenRowVersionIsEmptyOrWhitespace_ShouldFailWithRowVersionRequired(string rowVersion)
    {
        var command = new CompleteCareTaskCommand(
            Guid.NewGuid(),
            [Guid.NewGuid()],
            "Valid note",
            rowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired);
    }

    [TestCase("InvalidBase64!#$")]
    [TestCase("AAAA")] // 3 bytes decoded
    [TestCase("AQIDBAUGBwgJCgs=")] // 11 bytes decoded
    public void Validate_WhenRowVersionIsMalformedOrNotEightBytes_ShouldFailWithRowVersionInvalidFormat(string rowVersion)
    {
        var command = new CompleteCareTaskCommand(
            Guid.NewGuid(),
            [Guid.NewGuid()],
            "Valid note",
            rowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat);
    }
}
