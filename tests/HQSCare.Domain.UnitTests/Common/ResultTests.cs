using HQSCare.Domain.Common;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Common;

[TestFixture]
public class ResultTests
{
    [Test]
    public void Success_Should_Set_IsSuccess_To_True_And_Error_To_None()
    {
        var result = Result.Success();

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.IsFailure, Is.False);
            Assert.That(result.Error, Is.EqualTo(Error.None));
        });
    }

    [Test]
    public void Failure_Should_Set_IsFailure_To_True_And_Error_To_ProvidedError()
    {
        var error = Error.Validation("Test.Error", "Test validation error.");

        var result = Result.Failure(error);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(error));
        });
    }

    [Test]
    public void SuccessWithValue_Should_Contain_Value()
    {
        const int expectedValue = 42;

        var result = Result.Success(expectedValue);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.EqualTo(expectedValue));
            Assert.That(result.Error, Is.EqualTo(Error.None));
        });
    }

    [Test]
    public void FailureWithValue_AccessingValue_Should_Throw_InvalidOperationException()
    {
        var error = Error.NotFound("Item.NotFound", "Item was not found.");

        var result = Result.Failure<string>(error);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(error));
            Assert.That(() => result.Value, Throws.InvalidOperationException);
        });
    }
}
