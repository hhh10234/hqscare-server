using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Commands.UpdateCareTaskDetails;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks;

[TestFixture]
public class UpdateCareTaskDetailsCommandValidatorTests
{
    private static readonly string ValidRowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
    private UpdateCareTaskDetailsCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new UpdateCareTaskDetailsCommandValidator();
    }

    [Test]
    public void WhenCommandIsValid_ShouldPassValidation()
    {
        var command = new UpdateCareTaskDetailsCommand(
            Guid.NewGuid(),
            WorkInstructions: "Updated instructions",
            Notes: "Updated notes",
            ExecutionMethod: CareTaskExecutionMethod.Worker,
            PlannedResources: null,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void WhenIdIsEmpty_ShouldFailWithIdRequired()
    {
        var command = new UpdateCareTaskDetailsCommand(
            Guid.Empty,
            WorkInstructions: null,
            Notes: null,
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            PlannedResources: null,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(CareTaskValidationCodes.IdRequired);
    }

    [Test]
    public void WhenRowVersionIsEmpty_ShouldFailWithRowVersionRequired()
    {
        var command = new UpdateCareTaskDetailsCommand(
            Guid.NewGuid(),
            WorkInstructions: null,
            Notes: null,
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            PlannedResources: null,
            RowVersion: string.Empty);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired);
    }

    [TestCase("not-base64!")]
    [TestCase("AAAA")] // only 3 bytes
    [TestCase("AAAAAAAAAAAAAA==")] // 10 bytes
    public void WhenRowVersionIsInvalid_ShouldFailWithRowVersionInvalid(string invalidRowVersion)
    {
        var command = new UpdateCareTaskDetailsCommand(
            Guid.NewGuid(),
            WorkInstructions: null,
            Notes: null,
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            PlannedResources: null,
            RowVersion: invalidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalid);
    }

    [Test]
    public void WhenExecutionMethodIsInvalid_ShouldFailWithExecutionMethodInvalid()
    {
        var command = new UpdateCareTaskDetailsCommand(
            Guid.NewGuid(),
            WorkInstructions: null,
            Notes: null,
            ExecutionMethod: (CareTaskExecutionMethod)999,
            PlannedResources: null,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ExecutionMethod)
            .WithErrorCode(CareTaskValidationCodes.ExecutionMethodInvalid);
    }

    [Test]
    public void WhenWorkInstructionsTooLong_ShouldFailWithWorkInstructionsTooLong()
    {
        var command = new UpdateCareTaskDetailsCommand(
            Guid.NewGuid(),
            WorkInstructions: new string('a', 2001),
            Notes: null,
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            PlannedResources: null,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.WorkInstructions)
            .WithErrorCode(CareTaskValidationCodes.WorkInstructionsTooLong);
    }

    [Test]
    public void WhenNotesTooLong_ShouldFailWithNotesTooLong()
    {
        var command = new UpdateCareTaskDetailsCommand(
            Guid.NewGuid(),
            WorkInstructions: null,
            Notes: new string('a', 1001),
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            PlannedResources: null,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Notes)
            .WithErrorCode(CareTaskValidationCodes.NotesTooLong);
    }

    [Test]
    public void WhenPlannedResourcesHasDuplicateItem_ShouldFailWithPlannedResourcesDuplicateItem()
    {
        var itemId = Guid.NewGuid();
        var command = new UpdateCareTaskDetailsCommand(
            Guid.NewGuid(),
            WorkInstructions: null,
            Notes: null,
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            PlannedResources:
            [
                new PlannedResourceInputDto { InventoryItemId = itemId, PlannedQuantity = 5m },
                new PlannedResourceInputDto { InventoryItemId = itemId, PlannedQuantity = 3m }
            ],
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PlannedResources)
            .WithErrorCode(CareTaskValidationCodes.PlannedResourcesDuplicateItem);
    }

    [Test]
    public void WhenPlannedQuantityHasMoreThanFourDecimals_ShouldFailWithInvalidQuantity()
    {
        var command = new UpdateCareTaskDetailsCommand(
            Guid.NewGuid(),
            WorkInstructions: null,
            Notes: null,
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            PlannedResources:
            [
                new PlannedResourceInputDto { InventoryItemId = Guid.NewGuid(), PlannedQuantity = 1.12345m }
            ],
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("PlannedResources[0]")
            .WithErrorCode(CareTaskValidationCodes.PlannedResourcesInvalidQuantity);
    }

    [Test]
    public void WhenPlannedQuantityExceedsMaxBounds_ShouldFailWithInvalidQuantity()
    {
        var command = new UpdateCareTaskDetailsCommand(
            Guid.NewGuid(),
            WorkInstructions: null,
            Notes: null,
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            PlannedResources:
            [
                new PlannedResourceInputDto { InventoryItemId = Guid.NewGuid(), PlannedQuantity = 100_000_000_000_000m }
            ],
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("PlannedResources[0]")
            .WithErrorCode(CareTaskValidationCodes.PlannedResourcesInvalidQuantity);
    }

    [Test]
    public void WhenPlannedQuantityIsFourDecimalsAndWithinBounds_ShouldPass()
    {
        var command = new UpdateCareTaskDetailsCommand(
            Guid.NewGuid(),
            WorkInstructions: null,
            Notes: null,
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            PlannedResources:
            [
                new PlannedResourceInputDto { InventoryItemId = Guid.NewGuid(), PlannedQuantity = 99_999_999_999_999.9999m }
            ],
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor("PlannedResources[0]");
    }
}
