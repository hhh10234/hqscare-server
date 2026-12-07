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

        var matched = model.GetEntityTypes()
            .SelectMany(e => e.GetForeignKeys())
            .Where(CooperativeProtocolForeignKeyScope.IsCooperativeProtocolRelationship)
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
}
