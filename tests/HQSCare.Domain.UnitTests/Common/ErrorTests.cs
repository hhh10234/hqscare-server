using HQSCare.Domain.Common;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Common;

[TestFixture]
public class ErrorTests
{
    [Test]
    public void NotFound_Should_Create_Error_With_NotFound_Type()
    {
        var error = Error.NotFound("User.NotFound", "User does not exist.");

        Assert.Multiple(() =>
        {
            Assert.That(error.Code, Is.EqualTo("User.NotFound"));
            Assert.That(error.Description, Is.EqualTo("User does not exist."));
            Assert.That(error.Type, Is.EqualTo(ErrorType.NotFound));
        });
    }

    [Test]
    public void Validation_Should_Create_Error_With_Validation_Type()
    {
        var error = Error.Validation("Input.Invalid", "Input is invalid.");

        Assert.Multiple(() =>
        {
            Assert.That(error.Code, Is.EqualTo("Input.Invalid"));
            Assert.That(error.Description, Is.EqualTo("Input is invalid."));
            Assert.That(error.Type, Is.EqualTo(ErrorType.Validation));
        });
    }

    [Test]
    public void Conflict_Should_Create_Error_With_Conflict_Type()
    {
        var error = Error.Conflict("Order.AlreadyProcessed", "Order was already processed.");

        Assert.Multiple(() =>
        {
            Assert.That(error.Code, Is.EqualTo("Order.AlreadyProcessed"));
            Assert.That(error.Description, Is.EqualTo("Order was already processed."));
            Assert.That(error.Type, Is.EqualTo(ErrorType.Conflict));
        });
    }

    [Test]
    public void Unavailable_CreatesUnavailableTypedError()
    {
        var error = Error.Unavailable("Test.Unavailable", "Downstream delivery is unavailable.");

        Assert.Multiple(() =>
        {
            Assert.That(error.Code, Is.EqualTo("Test.Unavailable"));
            Assert.That(error.Type, Is.EqualTo(ErrorType.Unavailable));
        });
    }
}
