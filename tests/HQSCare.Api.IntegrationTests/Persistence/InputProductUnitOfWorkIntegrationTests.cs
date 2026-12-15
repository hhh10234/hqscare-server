using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

// Proves the two UnitOfWork translations added for UC-067 against SQL Server: they only fire when the handler's own
// check lost a race, so a unit test with fakes cannot reach them.
[TestFixture]
public class InputProductUnitOfWorkIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp() => _factory = new CustomWebApplicationFactory();

    [OneTimeTearDown]
    public void OneTimeTearDown() => _factory.Dispose();

    private static string Unique(string prefix) => $"{prefix} {Guid.NewGuid():N}";

    private async Task<Guid> SeedProductAsync(string name, string? manufacturer)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var product = InputProduct.Create(name, "Fertilizer", "Bag 50 kg", null, manufacturer, null);
        db.InputProducts.Add(product);
        await db.SaveChangesAsync();
        return product.Id;
    }

    private async Task SeedInventoryItemAsync(Guid inputProductId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var orchardLegacyCode = $"IP-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create($"Input Product Orchard {Guid.NewGuid():N}", "Test Address", 1000m);
        var unit = Unit.Create($"U-{Guid.NewGuid():N}"[..8], Unique("Kilogram"), "kg");
        db.MemberOrchards.Add(orchard);
        db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", orchardLegacyCode);
        db.Units.Add(unit);
        var item = InventoryItem.CreateConsumableMaterial(orchard.Id, "Mapped material", unit.Id, 50m, inputProductId);
        Assert.That(item.IsSuccess, Is.True, "Test inventory item must be valid.");
        db.InventoryItems.Add(item.Value);
        await db.SaveChangesAsync();
    }

    [Test]
    public async Task SaveChanges_WhenReferenceIsAddedBeforeDeleteIsSaved_ReturnsInUse()
    {
        var productId = await SeedProductAsync(Unique("Race delete"), "Maker A");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var product = await db.InputProducts.SingleAsync(p => p.Id == productId);

        // Another request maps the product into an orchard inventory after the delete handler's IsInUseAsync check.
        await SeedInventoryItemAsync(productId);
        db.InputProducts.Remove(product);

        var result = await unitOfWork.SaveChangesAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InputProductErrors.InUse));
        });
        using var verify = _factory.Services.CreateScope();
        var stillThere = await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .InputProducts.AnyAsync(p => p.Id == productId);
        Assert.That(stillThere, Is.True);
    }

    [TestCase("Maker A")]
    [TestCase(null)]
    public async Task SaveChanges_WhenConcurrentCreateHasSameNameAndManufacturer_ReturnsNameAlreadyExists(string? manufacturer)
    {
        var name = Unique("Race create");
        await SeedProductAsync(name, manufacturer);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        db.InputProducts.Add(InputProduct.Create(name, "Pesticide", "Bottle 1 L", null, manufacturer, null));

        var result = await unitOfWork.SaveChangesAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InputProductErrors.NameAlreadyExistsCode));
            Assert.That(result.Error.Description, Does.Contain(name));
        });
    }

    [Test]
    public async Task SaveChanges_WhenPrimaryKeyConflicts_UsesGenericUniqueErrorAndCanSaveAgain()
    {
        var originalName = Unique("Original product");
        var productId = await SeedProductAsync(originalName, null);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var duplicate = InputProduct.Create(Unique("Duplicate key"), "Pesticide", "Bottle 1 L", null, null, null);
        var entry = db.Entry(duplicate);
        entry.Property(product => product.Id).CurrentValue = productId;
        db.InputProducts.Add(duplicate);

        var failedSave = await unitOfWork.SaveChangesAsync(CancellationToken.None);
        Assert.That(failedSave.Error, Is.EqualTo(CommonErrors.UniqueConstraintViolation));

        entry.State = EntityState.Detached;
        var nextProduct = InputProduct.Create(Unique("Next save"), "Pesticide", "Bottle 1 L", null, null, null);
        db.InputProducts.Add(nextProduct);
        var nextSave = await unitOfWork.SaveChangesAsync(CancellationToken.None);

        using var readScope = _factory.Services.CreateScope();
        var read = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var original = await read.InputProducts.AsNoTracking().SingleAsync(product => product.Id == productId);
        var nextExists = await read.InputProducts.AsNoTracking().AnyAsync(product => product.Id == nextProduct.Id);
        Assert.Multiple(() =>
        {
            Assert.That(nextSave.IsSuccess, Is.True);
            Assert.That(original.ProductName, Is.EqualTo(originalName));
            Assert.That(nextExists, Is.True);
        });
    }

    [Test]
    public async Task SaveChanges_WhenInsertReferencesMissingProduct_StillThrows()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var orchardLegacyCode = $"IP-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create("Missing Product Orchard", "Test Address", 1000m);
        var unit = Unit.Create($"U-{Guid.NewGuid():N}"[..8], Unique("Litre"), "l");
        db.MemberOrchards.Add(orchard);
        db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", orchardLegacyCode);
        db.Units.Add(unit);
        var item = InventoryItem.CreateConsumableMaterial(orchard.Id, "Dangling material", unit.Id, 1m, Guid.NewGuid());
        Assert.That(item.IsSuccess, Is.True, "Test inventory item must be valid.");
        db.InventoryItems.Add(item.Value);

        Assert.That(async () => await unitOfWork.SaveChangesAsync(CancellationToken.None),
            Throws.InstanceOf<DbUpdateException>(),
            "Only a DELETE of an input product may be translated to InputProduct.InUse.");
    }
}
