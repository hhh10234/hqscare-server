using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.FruitTypes.Commands.CreateFruitType;
using HQSCare.Application.Features.FruitTypes.Commands.UpdateFruitType;
using HQSCare.Application.Features.FruitTypes.Commands.UpdateFruitTypeStatus;
using HQSCare.Application.Features.FruitTypes.Queries.GetFruitTypeById;
using HQSCare.Application.Features.FruitTypes.Queries.GetFruitTypesPaged;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.FruitTypes;

[TestFixture]
public class FruitTypeValidatorTests
{
    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Create_WhenRequiredTextMissing_ReturnsFieldCodes(string? value)
    {
        var result = new CreateFruitTypeCommandValidator()
            .TestValidate(new CreateFruitTypeCommand(value!, value!, null));
        result.ShouldHaveValidationErrorFor(x => x.Code).WithErrorCode(FruitTypeValidationCodes.CodeRequired);
        result.ShouldHaveValidationErrorFor(x => x.Name).WithErrorCode(FruitTypeValidationCodes.NameRequired);
    }

    [Test]
    public void Create_WhenTextTooLong_ReturnsFieldCodes()
    {
        var result = new CreateFruitTypeCommandValidator().TestValidate(
            new CreateFruitTypeCommand(new string('C', 51), new string('N', 151), new string('D', 501)));
        result.ShouldHaveValidationErrorFor(x => x.Code).WithErrorCode(FruitTypeValidationCodes.CodeTooLong);
        result.ShouldHaveValidationErrorFor(x => x.Name).WithErrorCode(FruitTypeValidationCodes.NameTooLong);
        result.ShouldHaveValidationErrorFor(x => x.Description).WithErrorCode(FruitTypeValidationCodes.DescriptionTooLong);
    }

    [Test]
    public void Create_WhenTrimmedTextAtStorageLimits_IsValid()
    {
        new CreateFruitTypeCommandValidator().TestValidate(new CreateFruitTypeCommand(
            $" {new string('C', 50)} ", $" {new string('N', 150)} ", $" {new string('D', 500)} "))
            .ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(0)]
    [TestCase(7)]
    [TestCase(9)]
    public void Update_WhenVersionLengthInvalid_ReturnsFieldCode(int length)
    {
        var result = new UpdateFruitTypeCommandValidator().TestValidate(
            new UpdateFruitTypeCommand(Guid.NewGuid(), "Name", null, new byte[length]));
        result.ShouldHaveValidationErrorFor(x => x.RowVersion).WithErrorCode(
            length == 0 ? FruitTypeValidationCodes.RowVersionRequired : FruitTypeValidationCodes.RowVersionInvalidFormat);
    }

    [Test]
    public void Update_WhenRequiredValuesMissing_ReturnsFieldCodes()
    {
        var result = new UpdateFruitTypeCommandValidator().TestValidate(
            new UpdateFruitTypeCommand(Guid.Empty, null!, null, null!));
        result.ShouldHaveValidationErrorFor(x => x.Id).WithErrorCode(FruitTypeValidationCodes.IdRequired);
        result.ShouldHaveValidationErrorFor(x => x.Name).WithErrorCode(FruitTypeValidationCodes.NameRequired);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion).WithErrorCode(FruitTypeValidationCodes.RowVersionRequired);
        new GetFruitTypeByIdQueryValidator().TestValidate(new GetFruitTypeByIdQuery(Guid.Empty))
            .ShouldHaveValidationErrorFor(x => x.Id).WithErrorCode(FruitTypeValidationCodes.IdRequired);
    }

    [Test]
    public void Update_WhenTextTooLong_ValidatesExistingStorageLimits()
    {
        var result = new UpdateFruitTypeCommandValidator().TestValidate(
            new UpdateFruitTypeCommand(Guid.NewGuid(), new string('N', 151), new string('D', 501), new byte[8]));
        result.ShouldHaveValidationErrorFor(x => x.Name).WithErrorCode(FruitTypeValidationCodes.NameTooLong);
        result.ShouldHaveValidationErrorFor(x => x.Description).WithErrorCode(FruitTypeValidationCodes.DescriptionTooLong);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Status_WhenBooleanProvided_IsValidWithoutReason(bool active)
    {
        new UpdateFruitTypeStatusCommandValidator().TestValidate(
            new UpdateFruitTypeStatusCommand(Guid.NewGuid(), active, new byte[8]))
            .ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Status_WhenMissingValues_ReturnsFieldCodes()
    {
        var result = new UpdateFruitTypeStatusCommandValidator().TestValidate(
            new UpdateFruitTypeStatusCommand(Guid.Empty, null, null!));
        result.ShouldHaveValidationErrorFor(x => x.Id).WithErrorCode(FruitTypeValidationCodes.IdRequired);
        result.ShouldHaveValidationErrorFor(x => x.IsActive).WithErrorCode(FruitTypeValidationCodes.IsActiveRequired);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion).WithErrorCode(FruitTypeValidationCodes.RowVersionRequired);
    }

    [TestCase(0, 20)]
    [TestCase(1, 0)]
    [TestCase(1, 101)]
    [TestCase(int.MaxValue, 100)]
    public void List_WhenPaginationInvalid_ReturnsFailure(int page, int size)
    {
        var result = new GetFruitTypesPagedQueryValidator()
            .Validate(new GetFruitTypesPagedQuery(page, size));
        Assert.That(result.IsValid, Is.False);
        Assert.That(result.Errors.All(e => e.ErrorCode.StartsWith("Common.", StringComparison.Ordinal)), Is.True);
    }

    [Test]
    public void List_WhenSearchOrStatusInvalid_ReturnsCodes()
    {
        var result = new GetFruitTypesPagedQueryValidator().TestValidate(
            new GetFruitTypesPagedQuery(SearchTerm: new string('S', 101), Status: (MasterDataStatus)0));
        result.ShouldHaveValidationErrorFor(x => x.SearchTerm).WithErrorCode(CommonValidationCodes.SearchTermTooLong);
        result.ShouldHaveValidationErrorFor(x => x.Status).WithErrorCode(FruitTypeValidationCodes.StatusInvalidValue);
        new GetFruitTypesPagedQueryValidator().TestValidate(new GetFruitTypesPagedQuery())
            .ShouldNotHaveAnyValidationErrors();
    }
}
