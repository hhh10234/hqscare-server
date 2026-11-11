using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Commands.RescheduleCareTask;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks;

[TestFixture]
public class RescheduleCareTaskCommandValidatorTests
{
    private static readonly string ValidRowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
    private RescheduleCareTaskCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new RescheduleCareTaskCommandValidator();
    }

    [Test]
    public void WhenCommandIsValid_ShouldPassValidation()
    {
        var command = new RescheduleCareTaskCommand(
            Guid.NewGuid(),
            NewExecutionDate: new DateOnly(2026, 11, 15),
            Reason: "Trời mưa bão",
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void WhenIdIsEmpty_ShouldFailWithIdRequired()
    {
        var command = new RescheduleCareTaskCommand(
            Guid.Empty,
            NewExecutionDate: new DateOnly(2026, 11, 15),
            Reason: null,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(CareTaskValidationCodes.IdRequired);
    }

    [Test]
    public void WhenRowVersionIsEmpty_ShouldFailWithRowVersionRequired()
    {
        var command = new RescheduleCareTaskCommand(
            Guid.NewGuid(),
            NewExecutionDate: new DateOnly(2026, 11, 15),
            Reason: null,
            RowVersion: string.Empty);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired);
    }

    [TestCase("not-valid-base64")]
    [TestCase("AAAA")] // 3 bytes
    public void WhenRowVersionIsInvalid_ShouldFailWithRowVersionInvalid(string invalidRowVersion)
    {
        var command = new RescheduleCareTaskCommand(
            Guid.NewGuid(),
            NewExecutionDate: new DateOnly(2026, 11, 15),
            Reason: null,
            RowVersion: invalidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalid);
    }

    [Test]
    public void WhenNewExecutionDateIsDefault_ShouldFailWithNewExecutionDateRequired()
    {
        var command = new RescheduleCareTaskCommand(
            Guid.NewGuid(),
            NewExecutionDate: default,
            Reason: null,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.NewExecutionDate)
            .WithErrorCode(CareTaskValidationCodes.NewExecutionDateRequired);
    }

    [Test]
    public void WhenReasonTooLong_ShouldFailWithReasonTooLong()
    {
        var command = new RescheduleCareTaskCommand(
            Guid.NewGuid(),
            NewExecutionDate: new DateOnly(2026, 11, 15),
            Reason: new string('a', 501),
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(CareTaskValidationCodes.ReasonTooLong);
    }
}
