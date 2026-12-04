using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class FruitTypeAndVarietyTests
{
    [Test]
    public void FruitType_Create_WithValidParameters_ShouldInitializeCorrectly()
    {
        // Act
        var fruitType = FruitType.Create("  Orchard Orange  ", "  Sweet orange variety  ");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(fruitType.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(fruitType.Name, Is.EqualTo("Orchard Orange"));
            Assert.That(fruitType.Description, Is.EqualTo("Sweet orange variety"));
            Assert.That(fruitType.Status, Is.EqualTo(MasterDataStatus.Active));
            Assert.That(fruitType.Varieties, Is.Empty);
        });
    }

    [Test]
    public void FruitType_RetireAndActivate_ShouldTransitionCorrectly()
    {
        var fruitType = FruitType.Create("Citrus");

        var retireResult = fruitType.Retire();
        Assert.Multiple(() =>
        {
            Assert.That(retireResult.IsSuccess, Is.True);
            Assert.That(fruitType.Status, Is.EqualTo(MasterDataStatus.Inactive));
        });

        var retireAgain = fruitType.Retire();
        Assert.Multiple(() =>
        {
            Assert.That(retireAgain.IsFailure, Is.True);
            Assert.That(retireAgain.Error.Code, Is.EqualTo(FruitTypeErrors.AlreadyInactive.Code));
        });

        var activateResult = fruitType.Activate();
        Assert.Multiple(() =>
        {
            Assert.That(activateResult.IsSuccess, Is.True);
            Assert.That(fruitType.Status, Is.EqualTo(MasterDataStatus.Active));
        });

        var activateAgain = fruitType.Activate();
        Assert.Multiple(() =>
        {
            Assert.That(activateAgain.IsFailure, Is.True);
            Assert.That(activateAgain.Error.Code, Is.EqualTo(FruitTypeErrors.AlreadyActive.Code));
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void FruitType_Create_WithInvalidName_ShouldThrowArgumentException(string? invalidName)
    {
        Assert.Catch<ArgumentException>(() => FruitType.Create(invalidName!, "Description"));
    }

    [Test]
    public void FruitType_Create_WithExceededNameLength_ShouldThrowArgumentException()
    {
        var longName = new string('A', FruitType.MaxNameLength + 1);
        Assert.Throws<ArgumentException>(() => FruitType.Create(longName));
    }

    [Test]
    public void Variety_Create_WithValidParameters_ShouldInitializeCorrectly()
    {
        // Arrange
        var fruitTypeId = Guid.NewGuid();

        // Act
        var variety = Variety.Create(fruitTypeId, "  Sweet orange  ", "  Description  ");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(variety.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(variety.FruitTypeId, Is.EqualTo(fruitTypeId));
            Assert.That(variety.Name, Is.EqualTo("Sweet orange"));
            Assert.That(variety.Description, Is.EqualTo("Description"));
            Assert.That(variety.Status, Is.EqualTo(MasterDataStatus.Active));
        });
    }

    [Test]
    public void Variety_RetireAndActivate_ShouldTransitionCorrectly()
    {
        var variety = Variety.Create(Guid.NewGuid(), "Variety 1");

        var retireResult = variety.Retire();
        Assert.Multiple(() =>
        {
            Assert.That(retireResult.IsSuccess, Is.True);
            Assert.That(variety.Status, Is.EqualTo(MasterDataStatus.Inactive));
        });

        var retireAgain = variety.Retire();
        Assert.Multiple(() =>
        {
            Assert.That(retireAgain.IsFailure, Is.True);
            Assert.That(retireAgain.Error.Code, Is.EqualTo(VarietyErrors.AlreadyInactive.Code));
        });

        var activateResult = variety.Activate();
        Assert.Multiple(() =>
        {
            Assert.That(activateResult.IsSuccess, Is.True);
            Assert.That(variety.Status, Is.EqualTo(MasterDataStatus.Active));
        });

        var activateAgain = variety.Activate();
        Assert.Multiple(() =>
        {
            Assert.That(activateAgain.IsFailure, Is.True);
            Assert.That(activateAgain.Error.Code, Is.EqualTo(VarietyErrors.AlreadyActive.Code));
        });
    }

    [Test]
    public void Variety_Create_WithEmptyFruitTypeId_ShouldThrowArgumentException()
    {
        Assert.Throws<ArgumentException>(() => Variety.Create(Guid.Empty, "Name"));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Variety_Create_WithInvalidName_ShouldThrowArgumentException(string? invalidName)
    {
        Assert.Catch<ArgumentException>(() => Variety.Create(Guid.NewGuid(), invalidName!));
    }
}
