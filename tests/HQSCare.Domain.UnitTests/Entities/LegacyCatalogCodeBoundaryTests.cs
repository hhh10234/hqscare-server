using System.Reflection;
using HQSCare.Domain.Entities;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public sealed class LegacyCatalogCodeBoundaryTests
{
    [TestCase(typeof(MemberOrchard), "OrchardCode")]
    [TestCase(typeof(Zone), "ZoneCode")]
    [TestCase(typeof(PlantingRow), "RowCode")]
    [TestCase(typeof(FruitType), "Code")]
    [TestCase(typeof(Variety), "Code")]
    public void Aggregate_DoesNotStoreOrAcceptLegacyCode(Type entityType, string legacyProperty)
    {
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags members = instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var mutationParameters = entityType.GetConstructors(instance).Cast<MethodBase>()
            .Concat(entityType.GetMethods(members)
                .Where(method => method.Name.StartsWith("Create", StringComparison.Ordinal)
                    || method.Name.StartsWith("Update", StringComparison.Ordinal)))
            .SelectMany(method => method.GetParameters());

        Assert.Multiple(() =>
        {
            Assert.That(entityType.GetProperty(legacyProperty, instance), Is.Null);
            Assert.That(entityType.GetFields(members).Where(field =>
                field.Name.Contains("code", StringComparison.OrdinalIgnoreCase)), Is.Empty);
            Assert.That(mutationParameters.Where(parameter =>
                parameter.Name!.Contains("code", StringComparison.OrdinalIgnoreCase)), Is.Empty);
        });
    }

    [Test]
    public void TechnicalCodes_KeepUnitAndNumericPlantPositionProperties()
    {
        Assert.Multiple(() =>
        {
            Assert.That(typeof(Unit).GetProperty(nameof(Unit.Code))!.PropertyType, Is.EqualTo(typeof(string)));
            Assert.That(typeof(PlantPosition).GetProperty(nameof(PlantPosition.PositionCode))!.PropertyType,
                Is.EqualTo(typeof(int)));
        });
    }
}
