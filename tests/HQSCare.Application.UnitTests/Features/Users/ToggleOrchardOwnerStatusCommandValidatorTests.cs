using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Users.Commands.ToggleOrchardOwnerStatus;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public class ToggleOrchardOwnerStatusCommandValidatorTests
{
    private ToggleOrchardOwnerStatusCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new ToggleOrchardOwnerStatusCommandValidator();
    }

    [Test]
    public void Validate_WhenCommandIsValid_ShouldNotHaveAnyValidationErrors()
    {
        var command = new ToggleOrchardOwnerStatusCommand(
            Guid.NewGuid(),
            IsActive: false,
            Reason: "Valid suspension reason",
            RowVersion: [1, 2, 3, 4, 5, 6, 7, 8]);

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenIsActiveNull_ShouldHaveIsActiveRequiredError()
    {
        var command = new ToggleOrchardOwnerStatusCommand(
            Guid.NewGuid(), null, "Valid reason", [1, 2, 3, 4, 5, 6, 7, 8]);

        _validator.TestValidate(command)
            .ShouldHaveValidationErrorFor(x => x.IsActive)
            .WithErrorCode(UserValidationCodes.IsActiveRequired);
    }

    [Test]
    public void Validate_WhenTargetUserIdEmpty_ShouldHaveIdRequiredError()
    {
        var command = new ToggleOrchardOwnerStatusCommand(
            Guid.Empty,
            IsActive: false,
            Reason: "Valid suspension reason",
            RowVersion: [1, 2, 3, 4, 5, 6, 7, 8]);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.TargetUserId)
            .WithErrorCode(UserValidationCodes.IdRequired);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenReasonEmpty_ShouldHaveReasonRequiredError(string? reason)
    {
        var command = new ToggleOrchardOwnerStatusCommand(
            Guid.NewGuid(),
            IsActive: false,
            Reason: reason,
            RowVersion: [1, 2, 3, 4, 5, 6, 7, 8]);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(UserValidationCodes.ReasonRequired);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenActivatingWithoutReason_ShouldHaveReasonRequiredError(string? reason)
    {
        var command = new ToggleOrchardOwnerStatusCommand(
            Guid.NewGuid(), true, reason, [1, 2, 3, 4, 5, 6, 7, 8]);

        _validator.TestValidate(command)
            .ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(UserValidationCodes.ReasonRequired);
    }

    [Test]
    public void Validate_WhenActivatingWithReason_ShouldNotHaveAnyValidationErrors()
    {
        var command = new ToggleOrchardOwnerStatusCommand(
            Guid.NewGuid(), true, "Audit passed and suspension lifted", [1, 2, 3, 4, 5, 6, 7, 8]);

        _validator.TestValidate(command).ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Validate_WhenReasonIsExactly500Chars_ShouldNotHaveAnyValidationErrors(bool isActive)
    {
        var command = new ToggleOrchardOwnerStatusCommand(
            Guid.NewGuid(), isActive, new string('A', 500), [1, 2, 3, 4, 5, 6, 7, 8]);

        _validator.TestValidate(command).ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Validate_WhenReasonExceeds500Chars_ShouldHaveReasonTooLongError(bool isActive)
    {
        var longReason = new string('A', 501);
        var command = new ToggleOrchardOwnerStatusCommand(
            Guid.NewGuid(),
            IsActive: isActive,
            Reason: longReason,
            RowVersion: [1, 2, 3, 4, 5, 6, 7, 8]);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(UserValidationCodes.ReasonTooLong);
    }

    [TestCase(null)]
    public void Validate_WhenRowVersionNullOrEmpty_ShouldHaveRowVersionRequiredError(byte[]? rowVersion)
    {
        var command = new ToggleOrchardOwnerStatusCommand(
            Guid.NewGuid(),
            IsActive: false,
            Reason: "Valid reason",
            RowVersion: rowVersion ?? []);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(UserValidationCodes.RowVersionRequired);
    }
}
