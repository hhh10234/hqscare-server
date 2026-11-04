using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.MemberOrchards.Commands.UpdateMemberOrchardInformation;
using HQSCare.Application.Features.MemberOrchards.Commands.UpdateMemberOrchardStatus;
using HQSCare.Application.Features.MemberOrchards.Queries.GetMemberOrchardById;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.MemberOrchards;

[TestFixture]
public class MemberOrchardUpdateValidatorTests
{
    private UpdateMemberOrchardInformationCommandValidator _information = null!;
    private UpdateMemberOrchardStatusCommandValidator _status = null!;

    [SetUp]
    public void SetUp()
    {
        _information = new UpdateMemberOrchardInformationCommandValidator();
        _status = new UpdateMemberOrchardStatusCommandValidator();
    }

    private static UpdateMemberOrchardInformationCommand ValidInformation() =>
        new(Guid.NewGuid(), "Orchard", "Address", 100.1234m, null, new byte[8]);

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Information_WhenRequiredTextMissing_ReportsFieldCodes(string? value)
    {
        var result = _information.TestValidate(
            ValidInformation() with { OrchardName = value!, Address = value! });

        result.ShouldHaveValidationErrorFor(x => x.OrchardName)
            .WithErrorCode(MemberOrchardValidationCodes.OrchardNameRequired);
        result.ShouldHaveValidationErrorFor(x => x.Address)
            .WithErrorCode(MemberOrchardValidationCodes.AddressRequired);
    }

    [Test]
    public void Information_WhenTextTooLong_ReportsStorageLimits()
    {
        var result = _information.TestValidate(ValidInformation() with
        {
            OrchardName = new string('N', 151),
            Address = new string('A', 251),
            ContactInformation = new string('C', 251)
        });

        result.ShouldHaveValidationErrorFor(x => x.OrchardName)
            .WithErrorCode(MemberOrchardValidationCodes.OrchardNameTooLong);
        result.ShouldHaveValidationErrorFor(x => x.Address)
            .WithErrorCode(MemberOrchardValidationCodes.AddressTooLong);
        result.ShouldHaveValidationErrorFor(x => x.ContactInformation)
            .WithErrorCode(MemberOrchardValidationCodes.ContactInformationTooLong);
    }

    [Test]
    public void Information_WhenTrimmedValuesAtLimits_AcceptsRequest()
    {
        var result = _information.TestValidate(ValidInformation() with
        {
            OrchardName = $" {new string('N', 150)} ",
            Address = $" {new string('A', 250)} ",
            ContactInformation = $" {new string('C', 250)} "
        });
        result.ShouldNotHaveAnyValidationErrors();
    }

    private static IEnumerable<TestCaseData> AreaCases()
    {
        yield return new TestCaseData(null, true).SetName("UpdateArea_Null_IsValid");
        yield return new TestCaseData(0m, true).SetName("UpdateArea_Zero_IsValid");
        yield return new TestCaseData(99999999999999.9999m, true).SetName("UpdateArea_Maximum_IsValid");
        yield return new TestCaseData(-1m, false).SetName("UpdateArea_Negative_IsInvalid");
        yield return new TestCaseData(100000000000000m, false).SetName("UpdateArea_Overflow_IsInvalid");
        yield return new TestCaseData(1.00001m, false).SetName("UpdateArea_ExtraPrecision_IsInvalid");
    }

    [TestCaseSource(nameof(AreaCases))]
    public void Information_WhenAreaProvided_ValidatesStorage(decimal? area, bool valid)
    {
        var result = _information.TestValidate(ValidInformation() with { ApproximateArea = area });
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

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(7)]
    [TestCase(9)]
    public void Updates_WhenVersionHasInvalidLength_ReportFieldCode(int length)
    {
        var version = new byte[length];
        var expectedCode = length == 0
            ? MemberOrchardValidationCodes.RowVersionRequired
            : MemberOrchardValidationCodes.RowVersionInvalidFormat;

        _information.TestValidate(ValidInformation() with { RowVersion = version })
            .ShouldHaveValidationErrorFor(x => x.RowVersion).WithErrorCode(expectedCode);
        _status.TestValidate(new UpdateMemberOrchardStatusCommand(Guid.NewGuid(), false, version))
            .ShouldHaveValidationErrorFor(x => x.RowVersion).WithErrorCode(expectedCode);
    }

    [Test]
    public void Updates_WhenVersionMissing_ReportRequired()
    {
        _information.TestValidate(ValidInformation() with { RowVersion = null! })
            .ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(MemberOrchardValidationCodes.RowVersionRequired);
        _status.TestValidate(new UpdateMemberOrchardStatusCommand(Guid.NewGuid(), false, null!))
            .ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(MemberOrchardValidationCodes.RowVersionRequired);
    }

    [Test]
    public void Status_WhenIsActiveMissing_ReportsRequired()
    {
        _status.TestValidate(new UpdateMemberOrchardStatusCommand(Guid.NewGuid(), null, new byte[8]))
            .ShouldHaveValidationErrorFor(x => x.IsActive)
            .WithErrorCode(MemberOrchardValidationCodes.IsActiveRequired);
    }

    [Test]
    public void Status_WhenActivating_IsValidWithoutReason()
    {
        _status.TestValidate(new UpdateMemberOrchardStatusCommand(Guid.NewGuid(), true, new byte[8]))
            .ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Status_WhenDeactivatingWithoutReason_ReportsRequired(string? reason)
    {
        _status.TestValidate(new UpdateMemberOrchardStatusCommand(Guid.NewGuid(), false, new byte[8], reason))
            .ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(MemberOrchardValidationCodes.ReasonRequired);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Status_WhenReasonExceedsLimit_ReportsTooLong(bool active)
    {
        _status.TestValidate(new UpdateMemberOrchardStatusCommand(
                Guid.NewGuid(), active, new byte[8], new string('R', 501)))
            .ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(MemberOrchardValidationCodes.ReasonTooLong);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Status_WhenTrimmedReasonAtLimit_AcceptsRequest(bool active)
    {
        _status.TestValidate(new UpdateMemberOrchardStatusCommand(
                Guid.NewGuid(), active, new byte[8], $" {new string('R', 500)} "))
            .ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Requests_WhenIdEmpty_ReportRequired()
    {
        _information.TestValidate(ValidInformation() with { Id = Guid.Empty })
            .ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(MemberOrchardValidationCodes.IdRequired);
        _status.TestValidate(new UpdateMemberOrchardStatusCommand(Guid.Empty, false, new byte[8]))
            .ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(MemberOrchardValidationCodes.IdRequired);
        new GetMemberOrchardByIdQueryValidator().TestValidate(new GetMemberOrchardByIdQuery(Guid.Empty))
            .ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(MemberOrchardValidationCodes.IdRequired);
    }
}
