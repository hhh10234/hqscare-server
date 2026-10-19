using HQSCare.Application.Common.Validation;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Common;

[TestFixture]
public class PropertyPathNormalizerTests
{
    [TestCase(null, "")]
    [TestCase("", "")]
    [TestCase("   ", "")]
    [TestCase("$", "")]
    [TestCase("$.", "")]
    [TestCase("Email", "email")]
    [TestCase("email", "email")]
    [TestCase("Address.Street", "address.street")]
    [TestCase("address.street", "address.street")]
    [TestCase("Items[0].Name", "items[0].name")]
    [TestCase("items[0].name", "items[0].name")]
    [TestCase("$.Email", "email")]
    [TestCase("$.email", "email")]
    [TestCase("$.Items[0].Name", "items[0].name")]
    [TestCase("$[0].Name", "[0].name")]
    [TestCase("Matrix[0][1].Value", "matrix[0][1].value")]
    [TestCase("Order.Customer.Address.Street", "order.customer.address.street")]
    public void Normalize_WithVariousInputs_ShouldReturnExpectedNormalizedPath(string? input, string expected)
    {
        // Act
        var result = PropertyPathNormalizer.Normalize(input);

        // Assert
        Assert.That(result, Is.EqualTo(expected));
    }
}
