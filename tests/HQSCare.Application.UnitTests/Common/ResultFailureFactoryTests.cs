using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Common;

[TestFixture]
public class ResultFailureFactoryTests
{
    [Test]
    public void ResultFailureFactory_Should_Create_FailureResult()
    {
        var factory = new ResultFailureFactory();
        var error = Error.Validation("Test.Error", "Validation failed.");

        var result = factory.Create(error);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(error));
        });
    }

    [Test]
    public void TypedResultFailureFactory_Should_Create_TypedFailureResult()
    {
        var factory = new TypedResultFailureFactory<Guid>();
        var error = Error.NotFound("Item.NotFound", "Item not found.");

        var result = factory.Create(error);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(error));
            Assert.That(() => result.Value, Throws.InvalidOperationException);
        });
    }
}
