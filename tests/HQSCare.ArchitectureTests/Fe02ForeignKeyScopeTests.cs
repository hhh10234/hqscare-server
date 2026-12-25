using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class Fe02ForeignKeyScopeTests
{
    [Test]
    public void TechnicalRelationships_MatchExactApprovedSet()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=Dummy;Trusted_Connection=True;", sql => sql.UseNetTopologySuite()).Options;
        using var db = new ApplicationDbContext(options);
        Type[] types = [typeof(StagedUpload), typeof(Fe02NotificationJob), typeof(Fe02NotificationRecipient), typeof(HQSCare.Domain.Entities.ContractAmendment),
            typeof(HQSCare.Domain.Entities.CommitmentAdjustmentRequest), typeof(HQSCare.Domain.Entities.ContractDocumentRemoval), typeof(HQSCare.Domain.Entities.BuyerShipment), typeof(HQSCare.Domain.Entities.BuyerShipmentLine),
            typeof(HQSCare.Domain.Entities.BuyerReturn), typeof(HQSCare.Domain.Entities.BuyerReturnLine), typeof(HQSCare.Domain.Entities.ContractDeliveryTranche),
            typeof(HQSCare.Domain.Entities.SettlementStatement), typeof(HQSCare.Domain.Entities.SettlementLine), typeof(HQSCare.Domain.Entities.SettlementDeduction)];
        var relationships = db.Model.GetEntityTypes().Where(x => types.Contains(x.ClrType)).SelectMany(x => x.GetForeignKeys()).ToList();
        Assert.That(relationships.Select(Fe02ForeignKeyScope.Describe), Is.EquivalentTo(Fe02ForeignKeyScope.Expected));
        Assert.That(relationships, Has.Count.EqualTo(11 + 14 + 4));
        foreach (var foreignKey in relationships)
        {
            Assert.Multiple(() =>
            {
                Assert.That(foreignKey.IsRequired, Is.EqualTo(foreignKey.Properties[0].Name is not ("TargetContractId" or "AttachmentId" or "NotificationId" or "AppendixAttachmentId"
                    or "InputHandoverLineId" or "ReplacementAttachmentId") && !(foreignKey.DeclaringEntityType.ClrType == typeof(HQSCare.Domain.Entities.BuyerReturnLine) &&
                    foreignKey.Properties[0].Name == "SettlementStatementId") ||
                    // A staged upload has its attachment only once claimed; a removal always names the removed one.
                    foreignKey.DeclaringEntityType.ClrType == typeof(HQSCare.Domain.Entities.ContractDocumentRemoval) && foreignKey.Properties[0].Name == "AttachmentId"));
                Assert.That(foreignKey.DeclaringEntityType.GetIndexes().Any(index => index.Properties.Take(foreignKey.Properties.Count).SequenceEqual(foreignKey.Properties))
                    || foreignKey.DeclaringEntityType.FindPrimaryKey()!.Properties.Take(foreignKey.Properties.Count).SequenceEqual(foreignKey.Properties), Is.True);
            });
        }
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(5)]
    public void Partition_ChangedComponent_IsNotExcluded(int component)
    {
        foreach (var original in Fe02ForeignKeyScope.Expected)
        {
            var changed = original;
            switch (component)
            {
                case 0: changed.Name += "_Unexpected"; break;
                case 1: changed.Child += "_Unexpected"; break;
                case 2: changed.Column += "_Unexpected"; break;
                case 3: changed.Parent += "_Unexpected"; break;
                case 4: changed.Key += "_Unexpected"; break;
                case 5: changed.Action = original.Action == DeleteBehavior.Cascade ? DeleteBehavior.Restrict : DeleteBehavior.Cascade; break;
            }
            Assert.Multiple(() =>
            {
                Assert.That(Fe02ForeignKeyScope.IsReviewedDefinition(original), Is.True);
                Assert.That(Fe02ForeignKeyScope.IsReviewedDefinition(changed), Is.False);
            });
        }
    }
}
