using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Commands.CancelCareTask;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks;

[TestFixture]
public class CancelCareTaskCommandValidatorTests
{
    private static readonly string ValidRowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
    private CancelCareTaskCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new CancelCareTaskCommandValidator();
    }

    [Test]
    public void WhenCommandIsValid_ShouldPassValidation()
    {
        var command = new CancelCareTaskCommand(
            Guid.NewGuid(),
            CancellationReason: "Hủy bỏ do thay đổi kế hoạch mùa vụ",
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void WhenIdIsEmpty_ShouldFailWithIdRequired()
    {
        var command = new CancelCareTaskCommand(
            Guid.Empty,
            CancellationReason: "Lý do hủy",
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(CareTaskValidationCodes.IdRequired);
    }

    [Test]
    public void WhenRowVersionIsEmpty_ShouldFailWithRowVersionRequired()
    {
        var command = new CancelCareTaskCommand(
            Guid.NewGuid(),
            CancellationReason: "Lý do hủy",
            RowVersion: string.Empty);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired);
    }

    [TestCase("invalid-base64")]
    [TestCase("AAAA")] // 3 bytes
    public void WhenRowVersionIsInvalid_ShouldFailWithRowVersionInvalid(string invalidRowVersion)
    {
        var command = new CancelCareTaskCommand(
            Guid.NewGuid(),
            CancellationReason: "Lý do hủy",
            RowVersion: invalidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalid);
    }

    [Test]
    public void WhenCancellationReasonIsEmpty_ShouldFailWithCancellationReasonRequired()
    {
        var command = new CancelCareTaskCommand(
            Guid.NewGuid(),
            CancellationReason: string.Empty,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.CancellationReason)
            .WithErrorCode(CareTaskValidationCodes.CancellationReasonRequired);
    }

    [Test]
    public void WhenCancellationReasonTooLong_ShouldFailWithCancellationReasonTooLong()
    {
        var command = new CancelCareTaskCommand(
            Guid.NewGuid(),
            CancellationReason: new string('a', 501),
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.CancellationReason)
            .WithErrorCode(CareTaskValidationCodes.CancellationReasonTooLong);
    }
}
