using FluentValidation;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CropSeasons.Commands.AdjustCarePlan;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.UnitTests.Features.CropSeasons.Commands;

[TestFixture]
public sealed class AdjustCarePlanCommandValidatorTests
{
    private AdjustCarePlanCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new AdjustCarePlanCommandValidator();
    }

    [Test]
    public void Validate_EmptyCropSeasonId_ReturnsIdRequired()
    {
        var command = CreateValidRecurringCommand() with { CropSeasonId = Guid.Empty };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.CropSeasonId)
            .WithErrorCode(CropSeasonValidationCodes.IdRequired);
    }

    [Test]
    public void Validate_EmptyCareActionId_ReturnsCareActionIdRequired()
    {
        var command = CreateValidRecurringCommand() with { CareActionId = Guid.Empty };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.CareActionId)
            .WithErrorCode(AdjustCarePlanValidationCodes.CareActionIdRequired);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_NullOrWhitespaceAdjustedRule_ReturnsAdjustedRuleRequired(string? adjustedRule)
    {
        var command = CreateValidRecurringCommand() with { AdjustedRule = adjustedRule };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.AdjustedRule)
            .WithErrorCode(AdjustCarePlanValidationCodes.AdjustedRuleRequired);
    }

    [Test]
    public void Validate_AdjustedRuleTrimmedLength500WithPadding_PassesValidation()
    {
        var command = CreateValidRecurringCommand() with { AdjustedRule = "  " + new string('A', 500) + "  " };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.AdjustedRule);
    }

    [Test]
    public void Validate_AdjustedRuleTrimmedLength501_ReturnsAdjustedRuleTooLong()
    {
        var command = CreateValidRecurringCommand() with { AdjustedRule = new string('A', 501) };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.AdjustedRule)
            .WithErrorCode(AdjustCarePlanValidationCodes.AdjustedRuleTooLong);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_NullOrWhitespaceReason_ReturnsReasonRequired(string? reason)
    {
        var command = CreateValidRecurringCommand() with { Reason = reason };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(AdjustCarePlanValidationCodes.ReasonRequired);
    }

    [Test]
    public void Validate_ReasonTrimmedLength500WithPadding_PassesValidation()
    {
        var command = CreateValidRecurringCommand() with { Reason = "  " + new string('R', 500) + "  " };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.Reason);
    }

    [Test]
    public void Validate_ReasonTrimmedLength501_ReturnsReasonTooLong()
    {
        var command = CreateValidRecurringCommand() with { Reason = new string('R', 501) };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(AdjustCarePlanValidationCodes.ReasonTooLong);
    }

    [Test]
    public void Validate_NullEffectiveDate_ReturnsEffectiveDateRequired()
    {
        var command = CreateValidRecurringCommand() with { EffectiveDate = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.EffectiveDate)
            .WithErrorCode(AdjustCarePlanValidationCodes.EffectiveDateRequired);
    }

    [Test]
    public void Validate_DefaultEffectiveDate_ReturnsEffectiveDateRequired()
    {
        var command = CreateValidRecurringCommand() with { EffectiveDate = default(DateOnly) };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.EffectiveDate)
            .WithErrorCode(AdjustCarePlanValidationCodes.EffectiveDateRequired);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Validate_NonPositiveNewCycleIntervalDays_ReturnsNewCycleIntervalDaysPositive(int interval)
    {
        var command = CreateValidRecurringCommand() with { NewCycleIntervalDays = interval };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.NewCycleIntervalDays)
            .WithErrorCode(AdjustCarePlanValidationCodes.NewCycleIntervalDaysPositive);
    }

    [Test]
    public void Validate_DefaultNewOneTimeDate_ReturnsNewOneTimeDateInvalidValue()
    {
        var command = CreateValidOneTimeCommand() with { NewOneTimeDate = default(DateOnly) };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.NewOneTimeDate)
            .WithErrorCode(AdjustCarePlanValidationCodes.NewOneTimeDateInvalidValue);
    }

    [Test]
    public void Validate_BothNewCycleIntervalDaysAndNewOneTimeDateProvided_ReturnsAdjustmentPayloadMutuallyExclusive()
    {
        var command = CreateValidRecurringCommand() with
        {
            NewCycleIntervalDays = 5,
            NewOneTimeDate = new DateOnly(2026, 11, 25)
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("AdjustmentPayload")
            .WithErrorCode(AdjustCarePlanValidationCodes.AdjustmentPayloadMutuallyExclusive);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_MissingOrWhitespaceRowVersion_ReturnsRowVersionRequired(string? rowVersion)
    {
        var command = CreateValidRecurringCommand() with { RowVersion = rowVersion };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CropSeasonValidationCodes.RowVersionRequired);
    }

    [TestCase("not-base-64")]
    [TestCase("AAAA")]
    [TestCase("AAAAAAAA")]
    [TestCase("AAAAAAAAAAAA")]
    public void Validate_InvalidRowVersionFormat_ReturnsRowVersionInvalidFormat(string rowVersion)
    {
        var command = CreateValidRecurringCommand() with { RowVersion = rowVersion };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CropSeasonValidationCodes.RowVersionInvalidFormat);
    }

    [Test]
    public void Validate_ValidRecurringCommand_PassesValidation()
    {
        var command = CreateValidRecurringCommand();
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_ValidOneTimeCommand_PassesValidation()
    {
        var command = CreateValidOneTimeCommand();
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_ValidInstructionsOnlyCommand_BothOptionalFieldsNull_PassesValidation()
    {
        var command = CreateValidRecurringCommand() with
        {
            NewCycleIntervalDays = null,
            NewOneTimeDate = null
        };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void AddApplication_RegistersAdjustCarePlanCommandValidatorAndFailureFactory()
    {
        var services = new ServiceCollection();
        HQSCare.Application.DependencyInjection.AddApplication(services);

        var validatorDescriptor = services.FirstOrDefault(d => d.ServiceType == typeof(IValidator<AdjustCarePlanCommand>));
        var failureFactoryDescriptor = services.FirstOrDefault(d => d.ServiceType == typeof(IResultFailureFactory<Result<AdjustCarePlanResponse>>));

        Assert.Multiple(() =>
        {
            Assert.That(validatorDescriptor, Is.Not.Null);
            Assert.That(validatorDescriptor!.ImplementationType, Is.EqualTo(typeof(AdjustCarePlanCommandValidator)));
            Assert.That(failureFactoryDescriptor, Is.Not.Null);
        });
    }

    [Test]
    public void CommandContract_DoesNotExposeClientActorOriginalRuleTargetStageOrStatus()
    {
        var propertyNames = typeof(AdjustCarePlanCommand)
            .GetProperties()
            .Select(p => p.Name)
            .ToArray();

        string[] expectedProperties =
        [
            nameof(AdjustCarePlanCommand.CropSeasonId),
            nameof(AdjustCarePlanCommand.CareActionId),
            nameof(AdjustCarePlanCommand.AdjustedRule),
            nameof(AdjustCarePlanCommand.Reason),
            nameof(AdjustCarePlanCommand.EffectiveDate),
            nameof(AdjustCarePlanCommand.NewCycleIntervalDays),
            nameof(AdjustCarePlanCommand.NewOneTimeDate),
            nameof(AdjustCarePlanCommand.RowVersion)
        ];

        Assert.That(propertyNames, Is.EquivalentTo(expectedProperties));
    }

    private static AdjustCarePlanCommand CreateValidRecurringCommand() => new(
        CropSeasonId: Guid.NewGuid(),
        CareActionId: Guid.NewGuid(),
        AdjustedRule: "Water every 3 days in the morning",
        Reason: "Hot weather requires more frequent irrigation",
        EffectiveDate: new DateOnly(2026, 11, 20),
        NewCycleIntervalDays: 3,
        NewOneTimeDate: null,
        RowVersion: Convert.ToBase64String(new byte[] { 0, 0, 0, 0, 0, 0, 1, 2 }));

    private static AdjustCarePlanCommand CreateValidOneTimeCommand() => new(
        CropSeasonId: Guid.NewGuid(),
        CareActionId: Guid.NewGuid(),
        AdjustedRule: "Prune branches on scheduled date",
        Reason: "Adjust one-time pruning milestone",
        EffectiveDate: new DateOnly(2026, 11, 20),
        NewCycleIntervalDays: null,
        NewOneTimeDate: new DateOnly(2026, 11, 25),
        RowVersion: Convert.ToBase64String(new byte[] { 0, 0, 0, 0, 0, 0, 1, 2 }));
}
