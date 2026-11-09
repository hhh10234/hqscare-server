using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Users.Commands.ResetOrchardOwnerAccess;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public class ResetOrchardOwnerAccessCommandValidatorTests
{
    [TestCase(null)]
    [TestCase(false)]
    public void Validate_WithoutIdentityConfirmation_RejectsReset(bool? identityVerified)
    {
        var validator = new ResetOrchardOwnerAccessCommandValidator();
        var command = new ResetOrchardOwnerAccessCommand(Guid.NewGuid(), identityVerified, "Identity checked", [1]);
        validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.IdentityVerified)
            .WithErrorCode(UserValidationCodes.IdentityVerifiedRequired);
    }

    [Test]
    public void Validate_WithConfirmedIdentityReasonAndVersion_AcceptsReset()
    {
        var validator = new ResetOrchardOwnerAccessCommandValidator();
        validator.TestValidate(new ResetOrchardOwnerAccessCommand(Guid.NewGuid(), true, "Owner verified", [1]))
            .ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WithoutReason_RejectsReset(string? reason)
    {
        var validator = new ResetOrchardOwnerAccessCommandValidator();
        validator.TestValidate(new ResetOrchardOwnerAccessCommand(Guid.NewGuid(), true, reason!, [1]))
            .ShouldHaveValidationErrorFor(x => x.Reason).WithErrorCode(UserValidationCodes.ReasonRequired);
    }

    [Test]
    public void Validate_WithMissingTargetAndVersionOrLongReason_ReportsAllErrors()
    {
        var validator = new ResetOrchardOwnerAccessCommandValidator();
        var result = validator.TestValidate(new ResetOrchardOwnerAccessCommand(Guid.Empty, true, new string('a', 501), []));
        result.ShouldHaveValidationErrorFor(x => x.TargetUserId).WithErrorCode(UserValidationCodes.IdRequired);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion).WithErrorCode(UserValidationCodes.RowVersionRequired);
        result.ShouldHaveValidationErrorFor(x => x.Reason).WithErrorCode(UserValidationCodes.ReasonTooLong);
    }
}
