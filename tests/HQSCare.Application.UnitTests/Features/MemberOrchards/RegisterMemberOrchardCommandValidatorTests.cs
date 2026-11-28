using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.MemberOrchards.Commands.RegisterMemberOrchard;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.MemberOrchards;

[TestFixture]
public class RegisterMemberOrchardCommandValidatorTests
{
    private RegisterMemberOrchardCommandValidator _validator = null!;

    [SetUp]
    public void SetUp() => _validator = new RegisterMemberOrchardCommandValidator();

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenRequiredTextMissing_ReturnsFieldCodes(string? value)
    {
        var result = _validator.TestValidate(
            new RegisterMemberOrchardCommand(value!, value!, value!, null, null, Guid.NewGuid()));

        result.ShouldHaveValidationErrorFor(x => x.OrchardName)
            .WithErrorCode(MemberOrchardValidationCodes.OrchardNameRequired);
        result.ShouldHaveValidationErrorFor(x => x.Address)
            .WithErrorCode(MemberOrchardValidationCodes.AddressRequired);
    }

    [Test]
    public void Validate_WhenCodeIsNull_AllowsRequest()
    {
        var command = new RegisterMemberOrchardCommand(null, "Name", "Address", null, null, Guid.NewGuid());

        _validator.TestValidate(command).ShouldNotHaveAnyValidationErrors();
    }

    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenCodeIsProvidedButBlank_ReturnsRequiredCode(string code)
    {
        var result = _validator.TestValidate(
            new RegisterMemberOrchardCommand(code, "Name", "Address", null, null, Guid.NewGuid()));

        result.ShouldHaveValidationErrorFor(x => x.OrchardCode)
            .WithErrorCode(MemberOrchardValidationCodes.OrchardCodeRequired);
    }

    [Test]
    public void Validate_WhenTextExceedsStorageLimits_ReturnsFieldCodes()
    {
        var command = new RegisterMemberOrchardCommand(
            new string('C', 51), new string('N', 151), new string('A', 251),
            null, new string('I', 251), Guid.NewGuid());

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.OrchardCode)
            .WithErrorCode(MemberOrchardValidationCodes.OrchardCodeTooLong);
        result.ShouldHaveValidationErrorFor(x => x.OrchardName)
            .WithErrorCode(MemberOrchardValidationCodes.OrchardNameTooLong);
        result.ShouldHaveValidationErrorFor(x => x.Address)
            .WithErrorCode(MemberOrchardValidationCodes.AddressTooLong);
        result.ShouldHaveValidationErrorFor(x => x.ContactInformation)
            .WithErrorCode(MemberOrchardValidationCodes.ContactInformationTooLong);
    }

    [Test]
    public void Validate_WhenTrimmedTextAtStorageLimits_AllowsRequest()
    {
        var command = new RegisterMemberOrchardCommand(
            $" {new string('C', 50)} ", $" {new string('N', 150)} ",
            $" {new string('A', 250)} ", null, $" {new string('I', 250)} ", Guid.NewGuid());

        _validator.TestValidate(command).ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenTargetOwnerMissing_ReturnsRequiredCode()
    {
        var result = _validator.TestValidate(
            new RegisterMemberOrchardCommand("CODE", "Name", "Address", null, null, Guid.Empty));
        result.ShouldHaveValidationErrorFor(x => x.TargetOwnerId)
            .WithErrorCode(MemberOrchardValidationCodes.TargetOwnerIdRequired);
    }

    private static IEnumerable<TestCaseData> AreaCases()
    {
        yield return new TestCaseData(null, true).SetName("Area_Null_IsAllowed");
        yield return new TestCaseData(0m, true).SetName("Area_Zero_IsAllowed");
        yield return new TestCaseData(1.23000m, true).SetName("Area_TrailingZeros_IsAllowed");
        yield return new TestCaseData(99999999999999.9999m, true).SetName("Area_Maximum_IsAllowed");
        yield return new TestCaseData(-0.0001m, false).SetName("Area_Negative_IsRejected");
        yield return new TestCaseData(100000000000000m, false).SetName("Area_Overflow_IsRejected");
        yield return new TestCaseData(1.00001m, false).SetName("Area_ExtraPrecision_IsRejected");
    }

    [TestCaseSource(nameof(AreaCases))]
    public void Validate_WhenAreaProvided_EnforcesDecimalStorage(decimal? area, bool valid)
    {
        var result = _validator.TestValidate(
            new RegisterMemberOrchardCommand("CODE", "Name", "Address", area, null, Guid.NewGuid()));

        if (valid)
        {
            result.ShouldNotHaveAnyValidationErrors();
        }
        else
        {
            result.ShouldHaveValidationErrorFor(x => x.ApproximateArea)
                .WithErrorCode(MemberOrchardValidationCodes.ApproximateAreaOutOfRange);
        }
    }
}
