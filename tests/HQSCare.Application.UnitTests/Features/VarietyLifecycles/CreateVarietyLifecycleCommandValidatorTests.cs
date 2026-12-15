using FluentValidation.TestHelper;
using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using NUnit.Framework;
using HQSCare.Application.Features.VarietyLifecycles.Validation;

namespace HQSCare.Application.UnitTests.Features.VarietyLifecycles;

[TestFixture]
public sealed class CreateVarietyLifecycleCommandValidatorTests
{
    private CreateVarietyLifecycleCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new CreateVarietyLifecycleCommandValidator();
    }

    [Test]
    public void Validate_MissingVarietyId_ReturnsVarietyIdRequired()
    {
        var command = new CreateVarietyLifecycleCommand(null, new DateOnly(2026, 11, 7), [CreateValidStage()]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.VarietyId)
            .WithErrorCode(VarietyLifecycleValidationCodes.VarietyIdRequired);
    }

    [Test]
    public void Validate_EmptyVarietyId_ReturnsVarietyIdRequired()
    {
        var command = new CreateVarietyLifecycleCommand(Guid.Empty, new DateOnly(2026, 11, 7), [CreateValidStage()]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.VarietyId)
            .WithErrorCode(VarietyLifecycleValidationCodes.VarietyIdRequired);
    }

    [Test]
    public void Validate_MissingEffectiveDate_ReturnsEffectiveDateRequired()
    {
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), null, [CreateValidStage()]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.EffectiveDate)
            .WithErrorCode(VarietyLifecycleValidationCodes.EffectiveDateRequired);
    }

    [Test]
    public void Validate_NullStages_ReturnsStagesRequired()
    {
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), null);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Stages)
            .WithErrorCode(VarietyLifecycleValidationCodes.StagesRequired);
    }

    [Test]
    public void Validate_EmptyStages_ReturnsStagesRequired()
    {
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), []);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Stages)
            .WithErrorCode(VarietyLifecycleValidationCodes.StagesRequired);
    }

    [Test]
    public void Validate_NullStageElement_ReturnsStagesElementRequired()
    {
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [null!]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Stages)
            .WithErrorCode(VarietyLifecycleValidationCodes.StagesElementRequired);
    }

    [Test]
    public void Validate_DuplicateStageOrder_ReturnsStageOrderDuplicate()
    {
        var stages = new List<CreateLifecycleStageInput>
        {
            CreateValidStage(1, "Stage 1"),
            CreateValidStage(1, "Stage 2")
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), stages);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Stages)
            .WithErrorCode(VarietyLifecycleValidationCodes.StageOrderDuplicate);
    }

    [Test]
    public void Validate_StageOrderZeroOrNegative_ReturnsStageOrderInvalid()
    {
        var stage = CreateValidStage(0, "Stage");
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].StageOrder")
            .WithErrorCode(VarietyLifecycleValidationCodes.StageOrderInvalid);
    }

    [Test]
    public void Validate_StageNameEmpty_ReturnsStageNameRequired()
    {
        var stage = CreateValidStage(1, "   ");
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].StageName")
            .WithErrorCode(VarietyLifecycleValidationCodes.StageNameRequired);
    }

    [Test]
    public void Validate_StageNameTooLong_ReturnsStageNameTooLong()
    {
        var stage = CreateValidStage(1, new string('A', 101));
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].StageName")
            .WithErrorCode(VarietyLifecycleValidationCodes.StageNameTooLong);
    }

    [Test]
    public void Validate_SeasonalStagesNull_ReturnsSeasonalStagesNotNull()
    {
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages = null
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesNotNull);
    }

    [Test]
    public void Validate_DuplicateSeasonalStageOrder_ReturnsSeasonalStageOrderDuplicate()
    {
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages =
            [
                CreateValidSeasonalStage(1, "SS1"),
                CreateValidSeasonalStage(1, "SS2")
            ]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageOrderDuplicate);
    }

    [Test]
    public void Validate_InvalidRecurrence_ReturnsRecurrenceInvalid()
    {
        var action = new CreateCareActionInput
        {
            CareType = "Watering",
            Recurrence = "InvalidType"
        };
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "SS 1",
                    CareActions = [action]
                }
            ]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[0].CareActions[0].Recurrence")
            .WithErrorCode(VarietyLifecycleValidationCodes.RecurrenceInvalid);
    }

    [Test]
    public void Validate_RecurringRuleInvalid_MissingCycleIntervalDays_ReturnsRecurringRuleInvalid()
    {
        var action = new CreateCareActionInput
        {
            CareType = "Watering",
            Recurrence = "Recurring",
            CycleIntervalDays = 0,
            Milestone = null
        };
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "SS 1",
                    CareActions = [action]
                }
            ]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[0].CareActions[0]")
            .WithErrorCode(VarietyLifecycleValidationCodes.RecurringRuleInvalid);
    }

    [Test]
    public void Validate_OneTimeRuleInvalid_MissingMilestone_ReturnsOneTimeRuleInvalid()
    {
        var action = new CreateCareActionInput
        {
            CareType = "Fertilizing",
            Recurrence = "OneTime",
            CycleIntervalDays = null,
            Milestone = "   "
        };
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "SS 1",
                    CareActions = [action]
                }
            ]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[0].CareActions[0]")
            .WithErrorCode(VarietyLifecycleValidationCodes.OneTimeRuleInvalid);
    }

    [Test]
    public void Validate_DefaultInputProductIdEmptyGuid_ReturnsDefaultInputProductIdInvalid()
    {
        var action = new CreateCareActionInput
        {
            CareType = "Fertilizing",
            Recurrence = "OneTime",
            Milestone = "Planting",
            DefaultInputProductId = Guid.Empty
        };
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "SS 1",
                    CareActions = [action]
                }
            ]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[0].CareActions[0].DefaultInputProductId")
            .WithErrorCode(VarietyLifecycleValidationCodes.DefaultInputProductIdInvalid);
    }

    [Test]
    public void Validate_DefaultQuantityNegative_ReturnsDefaultQuantityInvalid()
    {
        var action = new CreateCareActionInput
        {
            CareType = "Fertilizing",
            Recurrence = "OneTime",
            Milestone = "Planting",
            DefaultQuantity = -1.5m
        };
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "SS 1",
                    CareActions = [action]
                }
            ]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[0].CareActions[0].DefaultQuantity")
            .WithErrorCode(VarietyLifecycleValidationCodes.DefaultQuantityInvalid);
    }

    [Test]
    public void Validate_DefaultQuantityDecimalMaxValue_ReturnsDefaultQuantityInvalidWithoutOverflow()
    {
        var action = new CreateCareActionInput
        {
            CareType = "Fertilizing",
            Recurrence = "OneTime",
            Milestone = "Planting",
            DefaultQuantity = decimal.MaxValue
        };
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "SS 1",
                    CareActions = [action]
                }
            ]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[0].CareActions[0].DefaultQuantity")
            .WithErrorCode(VarietyLifecycleValidationCodes.DefaultQuantityInvalid);
        Assert.That(result.Errors.Any(e => e.ErrorCode == VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision), Is.False);
    }

    [Test]
    public void Validate_DefaultQuantityDecimalMinValue_ReturnsDefaultQuantityInvalidWithoutOverflow()
    {
        var action = new CreateCareActionInput
        {
            CareType = "Fertilizing",
            Recurrence = "OneTime",
            Milestone = "Planting",
            DefaultQuantity = decimal.MinValue
        };
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "SS 1",
                    CareActions = [action]
                }
            ]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[0].CareActions[0].DefaultQuantity")
            .WithErrorCode(VarietyLifecycleValidationCodes.DefaultQuantityInvalid);
        Assert.That(result.Errors.Any(e => e.ErrorCode == VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision), Is.False);
    }

    [Test]
    public void Validate_DefaultQuantityScalePrecisionExceeded_ReturnsDefaultQuantityScalePrecision()
    {
        var action = new CreateCareActionInput
        {
            CareType = "Fertilizing",
            Recurrence = "OneTime",
            Milestone = "Planting",
            DefaultQuantity = 1.12345m // 5 decimal places
        };
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "SS 1",
                    CareActions = [action]
                }
            ]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[0].CareActions[0].DefaultQuantity")
            .WithErrorCode(VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision);
    }

    [Test]
    public void Validate_NoSeasonalStagesAcrossAllStages_ReturnsSeasonalStagesRequired()
    {
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages = []
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Stages)
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesRequired);
    }

    [Test]
    public void Validate_NullSeasonalStageElement_ReturnsSeasonalStagesElementRequired()
    {
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages = [null!]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesElementRequired);
    }

    [Test]
    public void Validate_NullCareActions_ReturnsCareActionsNotNull()
    {
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "SS 1",
                    CareActions = null
                }
            ]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[0].CareActions")
            .WithErrorCode(VarietyLifecycleValidationCodes.CareActionsNotNull);
    }

    [Test]
    public void Validate_NullCareActionElement_ReturnsCareActionsElementRequired()
    {
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "SS 1",
                    CareActions = [null!]
                }
            ]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[0].CareActions")
            .WithErrorCode(VarietyLifecycleValidationCodes.CareActionsElementRequired);
    }

    [Test]
    public void Validate_CareTypeEmpty_ReturnsCareTypeRequired()
    {
        var action = new CreateCareActionInput
        {
            CareType = "   ",
            Recurrence = "Recurring",
            CycleIntervalDays = 7
        };
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "SS 1",
                    CareActions = [action]
                }
            ]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[0].CareActions[0].CareType")
            .WithErrorCode(VarietyLifecycleValidationCodes.CareTypeRequired);
    }

    [Test]
    public void Validate_CareTypeTooLong_ReturnsCareTypeTooLong()
    {
        var action = new CreateCareActionInput
        {
            CareType = new string('C', 101),
            Recurrence = "Recurring",
            CycleIntervalDays = 7
        };
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "SS 1",
                    CareActions = [action]
                }
            ]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[0].CareActions[0].CareType")
            .WithErrorCode(VarietyLifecycleValidationCodes.CareTypeTooLong);
    }

    [Test]
    public void Validate_SeasonalStageNameTooLong_ReturnsSeasonalStageNameTooLong()
    {
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = new string('S', 101),
                    CareActions = []
                }
            ]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[0].StageName")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageNameTooLong);
    }

    [Test]
    public void Validate_OneTimeRule_MilestoneExceeds150Chars_ReturnsOneTimeRuleInvalid()
    {
        var action = new CreateCareActionInput
        {
            CareType = "Pruning",
            Recurrence = "OneTime",
            Milestone = new string('M', 151)
        };
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "SS 1",
                    CareActions = [action]
                }
            ]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[0].CareActions[0]")
            .WithErrorCode(VarietyLifecycleValidationCodes.OneTimeRuleInvalid);
    }

    [Test]
    public void Validate_OneTimeRule_WithCycleIntervalDays_ReturnsOneTimeRuleInvalid()
    {
        var action = new CreateCareActionInput
        {
            CareType = "Pruning",
            Recurrence = "OneTime",
            Milestone = "Day 1",
            CycleIntervalDays = 10
        };
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "SS 1",
                    CareActions = [action]
                }
            ]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[0].CareActions[0]")
            .WithErrorCode(VarietyLifecycleValidationCodes.OneTimeRuleInvalid);
    }

    [Test]
    public void Validate_RecurringRule_WithMilestone_ReturnsRecurringRuleInvalid()
    {
        var action = new CreateCareActionInput
        {
            CareType = "Watering",
            Recurrence = "Recurring",
            CycleIntervalDays = 7,
            Milestone = "Planting"
        };
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "SS 1",
                    CareActions = [action]
                }
            ]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[0].CareActions[0]")
            .WithErrorCode(VarietyLifecycleValidationCodes.RecurringRuleInvalid);
    }

    [Test]
    public void Validate_DefaultQuantityExceedsMax_ReturnsDefaultQuantityInvalid()
    {
        var action = new CreateCareActionInput
        {
            CareType = "Fertilizing",
            Recurrence = "OneTime",
            Milestone = "Planting",
            DefaultQuantity = 100_000_000_000_000m
        };
        var stage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "SS 1",
                    CareActions = [action]
                }
            ]
        };
        var command = new CreateVarietyLifecycleCommand(Guid.NewGuid(), new DateOnly(2026, 11, 7), [stage]);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[0].CareActions[0].DefaultQuantity")
            .WithErrorCode(VarietyLifecycleValidationCodes.DefaultQuantityInvalid);
    }

    [Test]
    public void Validate_ValidCommand_HasNoValidationErrors()
    {
        var command = new CreateVarietyLifecycleCommand(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 7),
            [CreateValidStage()],
            ProtocolCode: "VG-MANGO-001",
            ProtocolName: "VietGAP Mango Protocol",
            ApproverTechnicalTitle: "Chief Agronomist",
            ApproverCredentialRef: "VG-CERT-001");

        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    private static CreateLifecycleStageInput CreateValidStage(int order = 1, string name = "Stage 1") =>
        new()
        {
            StageOrder = order,
            StageName = name,
            TechnicalGuidance = "Guidance",
            SeasonalStages = [CreateValidSeasonalStage()]
        };

    private static CreateSeasonalStageInput CreateValidSeasonalStage(int order = 1, string name = "Seasonal 1") =>
        new()
        {
            StageOrder = order,
            StageName = name,
            CareActions =
            [
                new CreateCareActionInput
                {
                    CareType = "Watering",
                    Recurrence = "Recurring",
                    CycleIntervalDays = 7,
                    Milestone = null,
                    Instructions = "Water gently",
                    DefaultInputProductId = Guid.NewGuid(),
                    DefaultQuantity = 10.5m
                }
            ]
        };
}
