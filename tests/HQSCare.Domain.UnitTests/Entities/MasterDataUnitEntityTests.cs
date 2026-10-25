using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class MasterDataUnitEntityTests
{
    [Test]
    public void Unit_Create_WithValidParameters_ShouldInitializeCorrectly()
    {
        // Act
        var unit = Unit.Create("  kg  ", "  Kilogram  ", "  Đơn vị khối lượng  ");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(unit.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(unit.Code, Is.EqualTo("KG"));
            Assert.That(unit.Name, Is.EqualTo("Kilogram"));
            Assert.That(unit.Description, Is.EqualTo("Đơn vị khối lượng"));
            Assert.That(unit.Status, Is.EqualTo(MasterDataStatus.Active));
        });
    }

    [Test]
    public void Unit_RetireAndActivate_ShouldTransitionCorrectly()
    {
        var unit = Unit.Create("LITER", "Liter");

        var retireResult = unit.Retire();
        Assert.Multiple(() =>
        {
            Assert.That(retireResult.IsSuccess, Is.True);
            Assert.That(unit.Status, Is.EqualTo(MasterDataStatus.Inactive));
        });

        var retireAgain = unit.Retire();
        Assert.Multiple(() =>
        {
            Assert.That(retireAgain.IsFailure, Is.True);
            Assert.That(retireAgain.Error.Code, Is.EqualTo(UnitErrors.AlreadyInactive.Code));
        });

        var activateResult = unit.Activate();
        Assert.Multiple(() =>
        {
            Assert.That(activateResult.IsSuccess, Is.True);
            Assert.That(unit.Status, Is.EqualTo(MasterDataStatus.Active));
        });

        var activateAgain = unit.Activate();
        Assert.Multiple(() =>
        {
            Assert.That(activateAgain.IsFailure, Is.True);
            Assert.That(activateAgain.Error.Code, Is.EqualTo(UnitErrors.AlreadyActive.Code));
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Unit_Create_WithInvalidName_ShouldThrowArgumentException(string? invalidName)
    {
        Assert.Catch<ArgumentException>(() => Unit.Create("KG", invalidName!));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Unit_Create_WithInvalidCode_ShouldThrowArgumentException(string? invalidCode)
    {
        Assert.Catch<ArgumentException>(() => Unit.Create(invalidCode!, "Kilogram"));
    }
}
