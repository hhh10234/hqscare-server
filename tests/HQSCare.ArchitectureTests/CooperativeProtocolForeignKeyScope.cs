using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

internal static class CooperativeProtocolForeignKeyScope
{
    public static bool IsCooperativeProtocolRelationship(IForeignKey foreignKey)
    {
        ArgumentNullException.ThrowIfNull(foreignKey);
        return IsLegacyRelationship(foreignKey) || IsOrchardScopeRelationship(foreignKey)
            || IsSeasonOperationRelationship(foreignKey)
            || (foreignKey.DeclaringEntityType.ClrType == typeof(DeliveryHold)
                && foreignKey.Properties.Count == 1 && foreignKey.IsRequired
                && foreignKey.DeleteBehavior == DeleteBehavior.Restrict
                && ((foreignKey.PrincipalEntityType.ClrType == typeof(CropSeason)
                        && foreignKey.Properties[0].Name == nameof(DeliveryHold.CropSeasonId))
                    || (foreignKey.PrincipalEntityType.ClrType == typeof(User)
                        && foreignKey.Properties[0].Name is nameof(DeliveryHold.HandlerId) or nameof(DeliveryHold.AssignedVerifierId))));
    }

    public static bool IsSeasonOperationRelationship(IForeignKey key) =>
        key.DeclaringEntityType.ClrType == typeof(SeasonOperation)
        && key.Properties.Count == 1 && key.IsRequired && key.DeleteBehavior == DeleteBehavior.Restrict
        && ((key.PrincipalEntityType.ClrType == typeof(CropSeason) && key.Properties[0].Name == nameof(SeasonOperation.CropSeasonId))
            || (key.PrincipalEntityType.ClrType == typeof(User) && key.Properties[0].Name == nameof(SeasonOperation.RecordedBy)));

    public static bool IsLegacyRelationship(IForeignKey foreignKey)
    {
        if (foreignKey.Properties.Count != 1)
        {
            return false;
        }

        var dependent = foreignKey.DeclaringEntityType.ClrType;
        var principal = foreignKey.PrincipalEntityType.ClrType;
        var property = foreignKey.Properties[0].Name;

        return (dependent == typeof(CareAction)
                && principal == typeof(InputProduct)
                && property == nameof(CareAction.DefaultInputProductId))
            || (dependent == typeof(VarietyLifecycle)
                && principal == typeof(User)
                && property == nameof(VarietyLifecycle.ApprovedByUserId))
            || (dependent == typeof(ProtocolAdoption)
                && ((principal == typeof(VarietyLifecycle) && property == nameof(ProtocolAdoption.VarietyLifecycleId))
                    || (principal == typeof(MemberOrchard) && property == nameof(ProtocolAdoption.MemberOrchardId))
                    || (principal == typeof(User) && property == nameof(ProtocolAdoption.AcknowledgedByUserId))
                    || (principal == typeof(CropSeason) && property == nameof(ProtocolAdoption.FirstAppliedCropSeasonId))))
            || (dependent == typeof(SeasonalCarePlan)
                && ((principal == typeof(VarietyLifecycle) && property == nameof(SeasonalCarePlan.VarietyLifecycleId))
                    || (principal == typeof(ProtocolAdoption) && property == nameof(SeasonalCarePlan.ProtocolAdoptionId))))
            || (dependent == typeof(ExpectedCare)
                && principal == typeof(User)
                && property == nameof(ExpectedCare.AssignedOwnerUserId))
            || (dependent == typeof(CarePlanAdjustment)
                && principal == typeof(User)
                && property == nameof(CarePlanAdjustment.ReviewedByUserId));
    }

    public static bool IsOrchardScopeRelationship(IForeignKey foreignKey)
    {
        var dependent = foreignKey.DeclaringEntityType.ClrType;
        var principal = foreignKey.PrincipalEntityType.ClrType;
        return (dependent == typeof(VarietyLifecycle)
                && principal == typeof(VarietyLifecycle)
                && HasProperties(foreignKey, nameof(VarietyLifecycle.BaseLifecycleId), nameof(VarietyLifecycle.VarietyId)))
            || (dependent == typeof(ProtocolOrchardScope)
                && ((principal == typeof(VarietyLifecycle)
                        && HasProperties(foreignKey, nameof(ProtocolOrchardScope.VarietyLifecycleId), nameof(ProtocolOrchardScope.VarietyId)))
                    || (principal == typeof(MemberOrchard)
                        && HasProperties(foreignKey, nameof(ProtocolOrchardScope.MemberOrchardId)))
                    || (principal == typeof(ProtocolOrchardScope)
                        && HasProperties(foreignKey, nameof(ProtocolOrchardScope.ReplacesScopeId)))));
    }

    private static bool HasProperties(IForeignKey foreignKey, params string[] propertyNames)
        => foreignKey.Properties.Select(property => property.Name).SequenceEqual(propertyNames);
}

[TestFixture]
public sealed class CooperativeProtocolForeignKeyScopeTests
{
    [Test]
    public void CooperativeProtocolRelationships_AllTenForeignKeys_ExistWithExpectedDeleteBehavior()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(x => x.UseNetTopologySuite())
            .Options;

        using var dbContext = new ApplicationDbContext(options);
        var model = dbContext.GetService<IDesignTimeModel>().Model;

        var operationKeys = model.FindEntityType(typeof(SeasonOperation))!.GetForeignKeys().ToArray();
        Assert.That(operationKeys, Has.Length.EqualTo(2));
        Assert.That(operationKeys.All(CooperativeProtocolForeignKeyScope.IsSeasonOperationRelationship), Is.True);
        Assert.That(operationKeys.Select(k => k.Properties.Single().Name),
            Is.EquivalentTo([nameof(SeasonOperation.CropSeasonId), nameof(SeasonOperation.RecordedBy)]));

        var matched = model.GetEntityTypes()
            .SelectMany(e => e.GetForeignKeys())
            .Where(CooperativeProtocolForeignKeyScope.IsLegacyRelationship)
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(matched, Has.Count.EqualTo(10),
                "Exactly 10 Cooperative VietGAP protocol foreign keys must be scoped.");
            Assert.That(matched.Count(fk => fk.DeleteBehavior == DeleteBehavior.SetNull), Is.EqualTo(1),
                "Only CareAction.DefaultInputProductId must use DeleteBehavior.SetNull.");
            Assert.That(matched.Count(fk => fk.DeleteBehavior == DeleteBehavior.Restrict), Is.EqualTo(9),
                "All other 9 Cooperative VietGAP protocol foreign keys must use DeleteBehavior.Restrict.");
        });
    }

    [Test]
    public void OrchardScopeRelationships_AllFourForeignKeys_UseExpectedPrincipalKeysAndNoAction()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(x => x.UseNetTopologySuite())
            .Options;

        using var dbContext = new ApplicationDbContext(options);
        var model = dbContext.GetService<IDesignTimeModel>().Model;
        var relationships = model.GetEntityTypes()
            .SelectMany(entity => entity.GetForeignKeys())
            .Where(CooperativeProtocolForeignKeyScope.IsOrchardScopeRelationship)
            .ToDictionary(foreignKey => foreignKey.Properties[0].Name);

        string[] expectedRelationshipProperties =
        [
            nameof(VarietyLifecycle.BaseLifecycleId),
            nameof(ProtocolOrchardScope.VarietyLifecycleId),
            nameof(ProtocolOrchardScope.MemberOrchardId),
            nameof(ProtocolOrchardScope.ReplacesScopeId),
        ];

        Assert.Multiple(() =>
        {
            Assert.That(relationships.Keys, Is.EquivalentTo(expectedRelationshipProperties));
            foreach (var relationship in relationships.Values)
            {
                Assert.That(relationship.DeleteBehavior, Is.EqualTo(DeleteBehavior.NoAction));
                var principalProperties = relationship.PrincipalKey.Properties.Select(property => property.Name);
                string[] expectedPrincipalProperties = relationship.PrincipalEntityType.ClrType == typeof(VarietyLifecycle)
                    ? [nameof(VarietyLifecycle.Id), nameof(VarietyLifecycle.VarietyId)]
                    : [nameof(VarietyLifecycle.Id)];
                Assert.That(principalProperties, Is.EqualTo(expectedPrincipalProperties));
            }
        });
    }
}
