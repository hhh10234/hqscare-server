using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Commands.RequestCareTaskRework;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks.Commands;

[TestFixture]
public class RequestCareTaskReworkCommandValidatorTests
{
    private static readonly string ValidRowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
    private const string ReworkReasonRequiredCode = "CareTask.ReworkReason.Required";
    private const string ReworkReasonMaxLengthCode = "CareTask.ReworkReason.MaxLength";

    private RequestCareTaskReworkCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new RequestCareTaskReworkCommandValidator();
    }

    [Test]
    public void Validate_WhenCommandIsValid_ShouldPassValidation()
    {
        var command = new RequestCareTaskReworkCommand(
            Guid.NewGuid(),
            ReworkReason: "Needs deeper pruning on northern branches",
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenIdIsEmpty_ShouldFailWithIdRequired()
    {
        var command = new RequestCareTaskReworkCommand(
            Guid.Empty,
            ReworkReason: "Valid rework reason",
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(CareTaskValidationCodes.IdRequired);
    }

    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenReworkReasonIsEmptyOrWhitespace_ShouldFailWithReworkReasonRequired(string reworkReason)
    {
        // UT-EXV-015: ReworkReason empty or whitespace-only fails with CareTask.ReworkReason.Required per SPEC §3.1 ACT-03, ERR-06
        var command = new RequestCareTaskReworkCommand(
            Guid.NewGuid(),
            ReworkReason: reworkReason,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ReworkReason)
            .WithErrorCode(ReworkReasonRequiredCode);
    }

    [Test]
    public void Validate_WhenReworkReasonExceeds500Characters_ShouldFailWithReworkReasonMaxLength()
    {
        // UT-EXV-016: ReworkReason > 500 characters fails with CareTask.ReworkReason.MaxLength per SPEC §3.1 ACT-03, ERR-06
        var command = new RequestCareTaskReworkCommand(
            Guid.NewGuid(),
            ReworkReason: new string('B', 501),
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ReworkReason)
            .WithErrorCode(ReworkReasonMaxLengthCode);
    }

    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenRowVersionIsEmptyOrWhitespace_ShouldFailWithRowVersionRequired(string rowVersion)
    {
        var command = new RequestCareTaskReworkCommand(
            Guid.NewGuid(),
            ReworkReason: "Valid reason",
            RowVersion: rowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired);
    }

    [TestCase("InvalidBase64!#$")]
    [TestCase("AAAA")] // 3 bytes
    public void Validate_WhenRowVersionIsMalformedOrNotEightBytes_ShouldFailWithRowVersionInvalidFormat(string rowVersion)
    {
        var command = new RequestCareTaskReworkCommand(
            Guid.NewGuid(),
            ReworkReason: "Valid reason",
            RowVersion: rowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat);
    }
}
