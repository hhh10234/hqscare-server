using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public sealed class PhiLegacyExecutionTransactionIntegrationTests
{
    [TestCase(false, TestName = "PhiAssessment_PreventsConcurrentCareTaskCompletionUntilCommit")]
    [TestCase(true, TestName = "PhiAssessment_PreventsConcurrentActualResourceUsageUntilCommit")]
    public async Task AssessAsync_HoldsLegacyExecutionFactsUntilCommit(bool postActualQuantity)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        var owner = await client.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var verifier = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        var now = TimeProvider.System.GetUtcNow();
        var harvestDate = HarvestRecordTestData.VietnamToday();
        using var assessmentScope = factory.Services.CreateScope();
        var assessmentDb = assessmentScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var (orchard, zone, _, season, _, unit) =
            await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(assessmentDb, owner.UserId, "PHILOCK");
        var stage = season.Stages.Single();
        var productName = $"Test pesticide {Guid.NewGuid():N}";
        var product = InputProduct.Create(productName, "Pesticide", "Bottle", preHarvestIntervalDays: 7);
        var inventory = InventoryItem.CreateConsumableMaterial(orchard.Id, productName, unit.Id, inputProductId: product.Id).Value;
        Assert.That(inventory.RecordStockReceipt(10m, 1m, now).IsSuccess, Is.True);

        var created = CareTask.CreateRoutine(orchard.Id, season.Id, stage.Id, CareTaskTargetScope.Zone,
            harvestDate, cropSeason: season, cropSeasonStage: stage, targetZoneId: zone.Id, targetZone: zone);
        Assert.That(created.IsSuccess, Is.True, created.Error.Description);
        var task = created.Value;
        Assert.That(task.AddPlannedResource(inventory, 1m, now).IsSuccess, Is.True);
        var resourceId = task.Resources.Single().Id;
        await assessmentDb.InputProducts.AddAsync(product);
        await assessmentDb.InventoryItems.AddAsync(inventory);
        await assessmentDb.CareTasks.AddAsync(task);
        await PhiHarvestTestData.SeedCoverageAsync(assessmentDb, season, owner.UserId, verifier.UserId, harvestDate, nonUse: true);

        var manager = assessmentScope.ServiceProvider.GetRequiredService<IPublicationTransactionManager>();
        var queries = assessmentScope.ServiceProvider.GetRequiredService<IPhiComplianceQueries>();
        using var writerScope = factory.Services.CreateScope();
        var writerDb = writerScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await writerDb.Database.OpenConnectionAsync();
        await writerDb.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 0");
        try
        {
            var update = postActualQuantity
                ? (FormattableString)$"UPDATE dbo.TaskResources SET ActualQuantityUsed = 1 WHERE Id = {resourceId}"
                : (FormattableString)$"UPDATE dbo.CareTasks SET Status = 'Completed', CompletedAt = {now} WHERE Id = {task.Id}";

            await using (var transaction = await manager.BeginPhiScopeAsync(season.Id))
            {
                var assessed = await queries.AssessAsync(season.Id, zone.Id, null, null, harvestDate, CancellationToken.None);
                Assert.Multiple(() =>
                {
                    Assert.That(assessed.Status, Is.EqualTo(PhiAssessmentStatus.Compliant), string.Join(", ", assessed.ReasonCodes));
                    Assert.That(assessed.ReasonCodes, Is.Empty);
                    Assert.That(assessed.Applications, Is.Empty);
                });
                var blocked = Assert.ThrowsAsync<SqlException>(async () => await writerDb.Database.ExecuteSqlInterpolatedAsync(update));
                Assert.That(blocked!.Number, Is.EqualTo(1222));
                await transaction.CommitAsync();
            }

            Assert.That(await writerDb.Database.ExecuteSqlInterpolatedAsync(update), Is.EqualTo(1));
            var reassessed = await queries.AssessAsync(season.Id, zone.Id, null, null, harvestDate, CancellationToken.None);
            Assert.Multiple(() =>
            {
                Assert.That(reassessed.Status, Is.EqualTo(PhiAssessmentStatus.InsufficientEvidence));
                Assert.That(reassessed.PermitsDelivery, Is.False);
                Assert.That(reassessed.PermitsAcceptance, Is.False);
                Assert.That(reassessed.ReasonCodes, Does.Contain(PhiReasonCode.MissingLabelBasis));
                Assert.That(reassessed.Applications.Single().TaskResourceId, Is.EqualTo(resourceId));
            });
        }
        finally
        {
            await writerDb.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT -1");
        }
    }
}
