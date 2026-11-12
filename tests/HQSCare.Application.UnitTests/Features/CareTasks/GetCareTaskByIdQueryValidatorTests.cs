using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Queries.GetCareTaskById;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks;

[TestFixture]
public class GetCareTaskByIdQueryValidatorTests
{
    private GetCareTaskByIdQueryValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetCareTaskByIdQueryValidator();
    }

    [Test]
    public void WhenIdIsEmpty_ShouldFailWithIdRequired()
    {
        var query = new GetCareTaskByIdQuery(Guid.Empty);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(CareTaskValidationCodes.IdRequired);
    }

    [Test]
    public void WhenIdIsValid_ShouldPassValidation()
    {
        var query = new GetCareTaskByIdQuery(Guid.NewGuid());
        var result = _validator.TestValidate(query);
        result.ShouldNotHaveAnyValidationErrors();
    }
}
