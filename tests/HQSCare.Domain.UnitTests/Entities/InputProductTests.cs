using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class InputProductTests
{
    [Test]
    public void InputProduct_Create_WithValidParameters_ShouldInitializeCorrectly()
    {
        // Act
        var product = InputProduct.Create(
            "  Phân bón NPK 20-20-15  ",
            "  Phân bón vô cơ  ",
            "  Bao 50kg  ",
            brand: "  Đầu Trâu  ",
            manufacturer: "  Bình Điền  ",
            activeIngredient: "  N, P, K  ");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(product.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(product.ProductName, Is.EqualTo("Phân bón NPK 20-20-15"));
            Assert.That(product.Category, Is.EqualTo("Phân bón vô cơ"));
            Assert.That(product.PurchasePackage, Is.EqualTo("Bao 50kg"));
            Assert.That(product.Brand, Is.EqualTo("Đầu Trâu"));
            Assert.That(product.Manufacturer, Is.EqualTo("Bình Điền"));
            Assert.That(product.ActiveIngredient, Is.EqualTo("N, P, K"));
            Assert.That(product.Status, Is.EqualTo(MasterDataStatus.Active));
        });
    }

    [Test]
    public void InputProduct_RetireAndActivate_ShouldTransitionCorrectly()
    {
        // Arrange
        var product = InputProduct.Create("Phân bón NPK", "Phân bón", "Bao 50kg");

        // Act & Assert 1
        var retireResult = product.Retire();
        Assert.Multiple(() =>
        {
            Assert.That(retireResult.IsSuccess, Is.True);
            Assert.That(product.Status, Is.EqualTo(MasterDataStatus.Inactive));
        });

        var retireAgain = product.Retire();
        Assert.Multiple(() =>
        {
            Assert.That(retireAgain.IsFailure, Is.True);
            Assert.That(retireAgain.Error.Code, Is.EqualTo(InputProductErrors.AlreadyInactive.Code));
        });

        // Act & Assert 2
        var activateResult = product.Activate();
        Assert.Multiple(() =>
        {
            Assert.That(activateResult.IsSuccess, Is.True);
            Assert.That(product.Status, Is.EqualTo(MasterDataStatus.Active));
        });

        var activateAgain = product.Activate();
        Assert.Multiple(() =>
        {
            Assert.That(activateAgain.IsFailure, Is.True);
            Assert.That(activateAgain.Error.Code, Is.EqualTo(InputProductErrors.AlreadyActive.Code));
        });
    }

    [Test]
    public void InputProduct_Update_ShouldUpdatePropertiesCorrectly()
    {
        // Arrange
        var product = InputProduct.Create("Phân bón NPK", "Phân bón", "Bao 50kg");

        // Act
        product.Update(
            "Phân bón NPK Cao Cấp",
            "Phân bón đặc biệt",
            "Bao 25kg",
            brand: "Đầu Trâu Vàng",
            manufacturer: "Bình Điền 2",
            activeIngredient: "N, P, K, Vi lượng");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(product.ProductName, Is.EqualTo("Phân bón NPK Cao Cấp"));
            Assert.That(product.Category, Is.EqualTo("Phân bón đặc biệt"));
            Assert.That(product.PurchasePackage, Is.EqualTo("Bao 25kg"));
            Assert.That(product.Brand, Is.EqualTo("Đầu Trâu Vàng"));
            Assert.That(product.Manufacturer, Is.EqualTo("Bình Điền 2"));
            Assert.That(product.ActiveIngredient, Is.EqualTo("N, P, K, Vi lượng"));
        });
    }

    [Test]
    public void InputProduct_Create_WithEmptyRequiredFields_ShouldThrowArgumentException()
    {
        Assert.Throws<ArgumentException>(() =>
            InputProduct.Create("", "Phân bón", "Bao 50kg"));

        Assert.Throws<ArgumentException>(() =>
            InputProduct.Create("Tên sản phẩm", "", "Bao 50kg"));

        Assert.Throws<ArgumentException>(() =>
            InputProduct.Create("Tên sản phẩm", "Phân bón", ""));
    }
}
