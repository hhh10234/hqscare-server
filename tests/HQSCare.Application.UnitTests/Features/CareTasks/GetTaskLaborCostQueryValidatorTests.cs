using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Queries.GetTaskLaborCost;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks;

[TestFixture]
public class GetTaskLaborCostQueryValidatorTests
{
    private GetTaskLaborCostQueryValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetTaskLaborCostQueryValidator();
    }

    [Test]
    public void Validate_ValidQuery_HasNoErrors()
    {
        var query = new GetTaskLaborCostQuery(Guid.NewGuid(), Guid.NewGuid());
        var result = _validator.TestValidate(query);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_EmptyOrchardId_ReturnsRequired()
    {
        var query = new GetTaskLaborCostQuery(Guid.Empty, Guid.NewGuid());
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(CareTaskValidationCodes.OrchardIdRequired);
        result.ShouldNotHaveValidationErrorFor(x => x.TaskId);
    }

    [Test]
    public void Validate_EmptyTaskId_ReturnsRequired()
    {
        var query = new GetTaskLaborCostQuery(Guid.NewGuid(), Guid.Empty);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.TaskId)
            .WithErrorCode(CareTaskValidationCodes.IdRequired);
        result.ShouldNotHaveValidationErrorFor(x => x.OrchardId);
    }

    [Test]
    public void Validate_BothIdsEmpty_ReturnsBothErrors()
    {
        var query = new GetTaskLaborCostQuery(Guid.Empty, Guid.Empty);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(CareTaskValidationCodes.OrchardIdRequired);
        result.ShouldHaveValidationErrorFor(x => x.TaskId)
            .WithErrorCode(CareTaskValidationCodes.IdRequired);
    }
}
