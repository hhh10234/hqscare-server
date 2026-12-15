using FluentValidation.TestHelper;
using HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using NUnit.Framework;
using HQSCare.Application.Features.VarietyLifecycles.Validation;

namespace HQSCare.Application.UnitTests.Features.VarietyLifecycles;

[TestFixture]
public sealed class UpdateVarietyLifecycleCommandValidatorTests
{
    private const string _validRowVersion = "AQIDBAUGBwg="; // 8 bytes base64
    private UpdateVarietyLifecycleCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new UpdateVarietyLifecycleCommandValidator();
    }

    [Test]
    public void Validate_MissingEffectiveDate_ReturnsEffectiveDateRequired()
    {
        var command = new UpdateVarietyLifecycleCommand(
            Guid.NewGuid(),
            null,
            _validRowVersion,
            "Reason",
            [CreateValidStage()]);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.EffectiveDate)
            .WithErrorCode(VarietyLifecycleValidationCodes.EffectiveDateRequired);
    }

    [Test]
    public void Validate_MissingRowVersion_ReturnsOnlyRowVersionRequired()
    {
        var command = new UpdateVarietyLifecycleCommand(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 7),
            null,
            "Reason",
            [CreateValidStage()]);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(VarietyLifecycleValidationCodes.RowVersionRequired);
        Assert.That(result.Errors.Any(e => e.ErrorCode == VarietyLifecycleValidationCodes.RowVersionInvalid), Is.False);
    }

    [Test]
    public void Validate_EmptyRowVersion_ReturnsOnlyRowVersionRequired()
    {
        var command = new UpdateVarietyLifecycleCommand(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 7),
            "",
            "Reason",
            [CreateValidStage()]);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(VarietyLifecycleValidationCodes.RowVersionRequired);
        Assert.That(result.Errors.Any(e => e.ErrorCode == VarietyLifecycleValidationCodes.RowVersionInvalid), Is.False);
    }

    [Test]
    public void Validate_InvalidBase64RowVersion_ReturnsRowVersionInvalid()
    {
        var command = new UpdateVarietyLifecycleCommand(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 7),
            "not-base64!",
            "Reason",
            [CreateValidStage()]);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(VarietyLifecycleValidationCodes.RowVersionInvalid);
    }

    [Test]
    public void Validate_RowVersionNot8Bytes_ReturnsRowVersionInvalid()
    {
        var command = new UpdateVarietyLifecycleCommand(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 7),
            Convert.ToBase64String([1, 2, 3]), // 3 bytes
            "Reason",
            [CreateValidStage()]);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(VarietyLifecycleValidationCodes.RowVersionInvalid);
    }

    [Test]
    public void Validate_EmptyId_ReturnsIdRequired()
    {
        var command = new UpdateVarietyLifecycleCommand(
            Guid.Empty,
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Reason",
            [CreateValidStage()]);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);
    }

    [Test]
    public void Validate_MissingStages_ReturnsStagesRequired()
    {
        var command = new UpdateVarietyLifecycleCommand(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Reason",
            null);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Stages)
            .WithErrorCode(VarietyLifecycleValidationCodes.StagesRequired);
    }

    [Test]
    public void Validate_EmptyStages_ReturnsStagesRequired()
    {
        var command = new UpdateVarietyLifecycleCommand(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Reason",
            []);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Stages)
            .WithErrorCode(VarietyLifecycleValidationCodes.StagesRequired);
    }

    [Test]
    public void Validate_NullStageElement_ReturnsStagesElementRequired()
    {
        var command = new UpdateVarietyLifecycleCommand(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Reason",
            [null!]);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Stages)
            .WithErrorCode(VarietyLifecycleValidationCodes.StagesElementRequired);
    }

    [Test]
    public void Validate_DuplicateStageOrder_ReturnsStageOrderDuplicate()
    {
        var stage1 = CreateValidStage();
        var stage2 = CreateValidStage();
        var command = new UpdateVarietyLifecycleCommand(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Reason",
            [stage1, stage2]);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Stages)
            .WithErrorCode(VarietyLifecycleValidationCodes.StageOrderDuplicate);
    }

    [Test]
    public void Validate_NoSeasonalStagesAcrossAllStages_ReturnsSeasonalStagesRequired()
    {
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Vegetative",
            SeasonalStages = []
        };
        var command = new UpdateVarietyLifecycleCommand(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Reason",
            [stage]);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Stages)
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesRequired);
    }

    [Test]
    public void Validate_ReasonExceeds500Chars_ReturnsReasonTooLong()
    {
        var command = new UpdateVarietyLifecycleCommand(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            new string('R', 501),
            [CreateValidStage()]);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(VarietyLifecycleValidationCodes.ReasonTooLong);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Validate_DesignatedScopeAndMissingApproval_RetainsRuleOrderAndPublishCondition(bool publishImmediately)
    {
        var command = new UpdateVarietyLifecycleCommand(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Update the protocol",
            [CreateValidStage()],
            StandardCode: " ",
            ScopeType: HQSCare.Domain.Enums.ProtocolScopeType.DesignatedOrchards,
            DesignatedOrchardIds: [Guid.Empty],
            PublishImmediately: publishImmediately);
        var result = _validator.Validate(command);
        var expected = new List<(string, string)>
        {
            ("StandardCode", VarietyLifecycleValidationCodes.StandardCodeRequired),
            ("DesignatedOrchardIds[0]", VarietyLifecycleValidationCodes.DesignatedOrchardsInvalidId)
        };
        if (publishImmediately)
        {
            expected.Add(("ApproverTechnicalTitle", VarietyLifecycleValidationCodes.ApproverTechnicalTitleRequired));
            expected.Add(("ApproverCredentialRef", VarietyLifecycleValidationCodes.ApproverCredentialRefRequired));
        }

        Assert.That(result.Errors.Select(error => (error.PropertyName, error.ErrorCode)), Is.EqualTo(expected));
    }

    [Test]
    public void Validate_ValidCommand_HasNoValidationErrors()
    {
        var command = new UpdateVarietyLifecycleCommand(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 7),
            _validRowVersion,
            "Updated version reason",
            [CreateValidStage()],
            ProtocolName: "VietGAP Mango Protocol v2",
            ApproverTechnicalTitle: "Chief Agronomist",
            ApproverCredentialRef: "VG-CERT-002",
            ChangeSummary: "Annual adjustment");

        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    private static CreateLifecycleStageInput CreateValidStage() =>
        new()
        {
            StageOrder = 1,
            StageName = "Vegetative",
            TechnicalGuidance = "Monitor growth",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "Early vegetative",
                    CareActions =
                    [
                        new CreateCareActionInput
                        {
                            CareType = "Watering",
                            Recurrence = "Recurring",
                            CycleIntervalDays = 7,
                            Milestone = null,
                            Instructions = "Water daily",
                            DefaultInputProductId = Guid.NewGuid(),
                            DefaultQuantity = 5.0m
                        }
                    ]
                }
            ]
        };
}
