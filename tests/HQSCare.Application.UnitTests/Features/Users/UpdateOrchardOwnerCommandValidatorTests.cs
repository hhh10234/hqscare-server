using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Users.Commands.UpdateOrchardOwner;
using HQSCare.Domain.Entities;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public class UpdateOrchardOwnerCommandValidatorTests
{
    private UpdateOrchardOwnerCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new UpdateOrchardOwnerCommandValidator();
    }

    [Test]
    public void Validate_WhenCommandIsValid_ShouldNotHaveAnyValidationErrors()
    {
        var command = new UpdateOrchardOwnerCommand(
            Guid.NewGuid(),
            "Valid Full Name",
            "0912345678",
            "owner@example.com",
            [1, 2, 3, 4]);

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenTargetUserIdEmpty_ShouldHaveIdRequiredError()
    {
        var command = new UpdateOrchardOwnerCommand(
            Guid.Empty,
            "Valid Full Name",
            "0912345678",
            "owner@example.com",
            [1, 2, 3, 4]);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.TargetUserId)
            .WithErrorCode(UserValidationCodes.IdRequired);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenFullNameEmpty_ShouldHaveFullNameRequiredError(string? fullName)
    {
        var command = new UpdateOrchardOwnerCommand(
            Guid.NewGuid(),
            fullName!,
            "0912345678",
            "owner@example.com",
            [1, 2, 3, 4]);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.FullName)
            .WithErrorCode(UserValidationCodes.FullNameRequired);
    }

    [Test]
    public void Validate_WhenFullNameTooLong_ShouldHaveFullNameTooLongError()
    {
        var longFullName = new string('a', User.MaxFullNameLength + 1);
        var command = new UpdateOrchardOwnerCommand(
            Guid.NewGuid(),
            longFullName,
            "0912345678",
            "owner@example.com",
            [1, 2, 3, 4]);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.FullName)
            .WithErrorCode(UserValidationCodes.FullNameTooLong);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenPhoneNumberEmpty_ShouldHavePhoneNumberRequiredError(string? phoneNumber)
    {
        var command = new UpdateOrchardOwnerCommand(
            Guid.NewGuid(),
            "Valid Full Name",
            phoneNumber!,
            "owner@example.com",
            [1, 2, 3, 4]);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.PhoneNumber)
            .WithErrorCode(UserValidationCodes.PhoneNumberRequired);
    }

    [TestCase("12345")]
    [TestCase("phone12345")]
    [TestCase("+123456789012345678901")]
    public void Validate_WhenPhoneNumberInvalidFormat_ShouldHavePhoneNumberInvalidFormatError(string phoneNumber)
    {
        var command = new UpdateOrchardOwnerCommand(
            Guid.NewGuid(),
            "Valid Full Name",
            phoneNumber,
            "owner@example.com",
            [1, 2, 3, 4]);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.PhoneNumber)
            .WithErrorCode(UserValidationCodes.PhoneNumberInvalidFormat);
    }

    [Test]
    public void Validate_WhenRowVersionNull_ShouldHaveRowVersionRequiredError()
    {
        var command = new UpdateOrchardOwnerCommand(
            Guid.NewGuid(),
            "Valid Full Name",
            "0912345678",
            "owner@example.com",
            null!);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(UserValidationCodes.RowVersionRequired);
    }

    [Test]
    public void Validate_WhenRowVersionEmpty_ShouldHaveRowVersionRequiredError()
    {
        var command = new UpdateOrchardOwnerCommand(
            Guid.NewGuid(),
            "Valid Full Name",
            "0912345678",
            "owner@example.com",
            []);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(UserValidationCodes.RowVersionRequired);
    }

    [TestCase(null, UserValidationCodes.EmailRequired)]
    [TestCase("", UserValidationCodes.EmailRequired)]
    [TestCase("   ", UserValidationCodes.EmailRequired)]
    [TestCase("invalid", UserValidationCodes.EmailInvalidFormat)]
    public void Validate_WhenEmailInvalid_ReturnsCatalogCode(string? email, string code)
    {
        var command = new UpdateOrchardOwnerCommand(Guid.NewGuid(), "Owner", "0912345678", email!, [1]);

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.Email).WithErrorCode(code);
    }

    [Test]
    public void Validate_WhenEmailTooLong_ReturnsLengthCode()
    {
        var command = new UpdateOrchardOwnerCommand(Guid.NewGuid(), "Owner", "0912345678",
            new string('a', User.MaxEmailLength) + "@example.com", [1]);

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorCode(UserValidationCodes.EmailTooLong);
    }

    [Test]
    public void Validate_WhenInputsHaveSurroundingWhitespace_NormalizesAndPassesValidation()
    {
        var command = new UpdateOrchardOwnerCommand(
            Guid.NewGuid(),
            "   Valid Full Name   ",
            "   0912345678   ",
            "owner@example.com",
            [1, 2, 3, 4]);

        var result = _validator.TestValidate(command);

        Assert.Multiple(() =>
        {
            result.ShouldNotHaveAnyValidationErrors();
            Assert.That(command.FullName, Is.EqualTo("Valid Full Name"));
            Assert.That(command.PhoneNumber, Is.EqualTo("0912345678"));
        });
    }
}
