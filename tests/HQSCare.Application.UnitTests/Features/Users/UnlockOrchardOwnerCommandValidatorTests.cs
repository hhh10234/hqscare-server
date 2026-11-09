using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Users.Commands.UnlockOrchardOwner;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public class UnlockOrchardOwnerCommandValidatorTests
{
    private UnlockOrchardOwnerCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new UnlockOrchardOwnerCommandValidator();
    }

    [Test]
    public void Validate_WhenCommandIsValid_ShouldNotHaveAnyValidationErrors()
    {
        var command = new UnlockOrchardOwnerCommand(
            Guid.NewGuid(),
            Reason: "Owner verified identity at cooperative office");

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenTargetUserIdEmpty_ShouldHaveIdRequiredError()
    {
        var command = new UnlockOrchardOwnerCommand(
            Guid.Empty,
            Reason: "Owner verified identity at cooperative office");

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.TargetUserId)
            .WithErrorCode(UserValidationCodes.IdRequired);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenReasonEmpty_ShouldHaveReasonRequiredError(string? reason)
    {
        var command = new UnlockOrchardOwnerCommand(
            Guid.NewGuid(),
            Reason: reason!);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(UserValidationCodes.ReasonRequired);
    }

    [Test]
    public void Validate_WhenReasonExceeds500Chars_ShouldHaveReasonTooLongError()
    {
        var longReason = new string('B', 501);
        var command = new UnlockOrchardOwnerCommand(
            Guid.NewGuid(),
            Reason: longReason);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(UserValidationCodes.ReasonTooLong);
    }
}
