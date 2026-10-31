using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Common;

[TestFixture]
public class ValidationErrorTests
{
    private static readonly string[] _expectedFieldOrder = ["fieldA", "fieldB", "fieldC"];

    [Test]
    public void ValidationError_Should_Contain_Errors_And_ValidationErrors()
    {
        var errorsDict = new Dictionary<string, string[]>
        {
            ["email"] = ["Email is required."],
        };

        var items = new List<ValidationErrorItem>
        {
            new("email", "User.Email.Required", "Email is required."),
        };

        var validationError = new ValidationError(errorsDict, items);

        Assert.Multiple(() =>
        {
            Assert.That(validationError, Is.InstanceOf<Error>());
            Assert.That(validationError.Code, Is.EqualTo(ValidationErrorCodes.ValidationFailed));
            Assert.That(validationError.Code, Is.EqualTo("Common.ValidationFailed"));
            Assert.That(validationError.Type, Is.EqualTo(ErrorType.Validation));
            Assert.That(validationError.Errors, Contains.Key("email"));
            Assert.That(validationError.ValidationErrors, Has.Count.EqualTo(1));
            Assert.That(validationError.ValidationErrors[0].Field, Is.EqualTo("email"));
            Assert.That(validationError.ValidationErrors[0].Code, Is.EqualTo("User.Email.Required"));
        });
    }

    [Test]
    public void FromItems_WhenDuplicateMessagesForSameField_DeduplicatesErrorsDictionaryAndPreservesAllValidationErrorsAndFieldOrder()
    {
        // Arrange: hai item cùng field, cùng message + các item khác field để kiểm tra thứ tự
        var items = new List<ValidationErrorItem>
        {
            new("fieldA", "User.FieldA.Required", "Field A is required."),
            new("fieldB", "User.FieldB.Required", "Field B is required."),
            new("fieldA", "User.FieldA.Duplicate", "Field A is required."),
            new("fieldC", "User.FieldC.Invalid", "Field C is invalid."),
        };

        // Act
        var validationError = ValidationError.FromItems(items);

        // Assert
        Assert.Multiple(() =>
        {
            // Thứ tự field giữ như đầu vào: fieldA, fieldB, fieldC
            Assert.That(validationError.Errors.Keys, Is.EqualTo(_expectedFieldOrder));

            // Hai item cùng field, cùng message -> errors[field] có đúng 1 message
            Assert.That(validationError.Errors["fieldA"], Has.Length.EqualTo(1));
            Assert.That(validationError.Errors["fieldA"][0], Is.EqualTo("Field A is required."));

            // validationErrors giữ đủ cả 4 item (đủ 2 item cho fieldA)
            Assert.That(validationError.ValidationErrors, Has.Count.EqualTo(4));
            Assert.That(validationError.ValidationErrors[0].Field, Is.EqualTo("fieldA"));
            Assert.That(validationError.ValidationErrors[0].Code, Is.EqualTo("User.FieldA.Required"));
            Assert.That(validationError.ValidationErrors[2].Field, Is.EqualTo("fieldA"));
            Assert.That(validationError.ValidationErrors[2].Code, Is.EqualTo("User.FieldA.Duplicate"));
        });
    }
}
