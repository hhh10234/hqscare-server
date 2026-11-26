using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

internal static class WorkerPortalForeignKeyScope
{
    public static bool IsWorkerPortalSecurityRelationship(IForeignKey foreignKey)
    {
        ArgumentNullException.ThrowIfNull(foreignKey);

        var dependent = foreignKey.DeclaringEntityType.ClrType;
        var principal = foreignKey.PrincipalEntityType.ClrType;

        if (foreignKey.Properties.Count == 1)
        {
            var property = foreignKey.Properties[0].Name;

            return (dependent == typeof(WorkerTaskSecurityState) && principal == typeof(CareTask)
                    && property == nameof(WorkerTaskSecurityState.CareTaskId))
                || (dependent == typeof(WorkerPortalSession) && principal == typeof(CareTask)
                    && property == nameof(WorkerPortalSession.CareTaskId))
                || (dependent == typeof(WorkerPortalSession) && principal == typeof(Worker)
                    && property == nameof(WorkerPortalSession.WorkerId))
                || (dependent == typeof(WorkerRejoinAdmissionReservation) && principal == typeof(CareTask)
                    && property == nameof(WorkerRejoinAdmissionReservation.CareTaskId))
                || (dependent == typeof(WorkerRejoinAdmissionReservation) && principal == typeof(WorkerPortalSession)
                    && property == nameof(WorkerRejoinAdmissionReservation.BootstrapSessionId))
                || (dependent == typeof(WorkerRejoinRequest) && principal == typeof(CareTask)
                    && property == nameof(WorkerRejoinRequest.CareTaskId))
                || (dependent == typeof(WorkerRejoinRequest) && principal == typeof(Worker)
                    && property == nameof(WorkerRejoinRequest.SelectedWorkerId))
                || (dependent == typeof(WorkerRejoinRequest) && principal == typeof(WorkerRejoinAdmissionReservation)
                    && property == nameof(WorkerRejoinRequest.ReservationId))
                || (dependent == typeof(CareTaskCompletionDataset) && principal == typeof(CareTask)
                    && property == nameof(CareTaskCompletionDataset.CareTaskId))
                || (dependent == typeof(CareTaskCompletionProjectionHead) && principal == typeof(CareTask)
                    && property == nameof(CareTaskCompletionProjectionHead.CareTaskId))
                || (dependent == typeof(CareTaskCompletionProjectionRecord) && principal == typeof(CareTaskCompletionDataset)
                    && property == nameof(CareTaskCompletionProjectionRecord.DatasetId))
                || (dependent == typeof(WorkerPhotoBinding) && principal == typeof(Attachment)
                    && property == nameof(WorkerPhotoBinding.AttachmentId))
                || (dependent == typeof(WorkerPhotoBinding) && principal == typeof(CareTask)
                    && property == nameof(WorkerPhotoBinding.CareTaskId))
                || (dependent == typeof(WorkerPhotoBinding) && principal == typeof(Worker)
                    && property == nameof(WorkerPhotoBinding.WorkerId))
                || (dependent == typeof(WorkerPhotoBinding) && principal == typeof(WorkerPortalSession)
                    && property == nameof(WorkerPhotoBinding.WorkerSessionId));
        }

        if (foreignKey.Properties.Count == 2)
        {
            var prop0 = foreignKey.Properties[0].Name;
            var prop1 = foreignKey.Properties[1].Name;

            return (dependent == typeof(CareTaskCompletionProjectionHead)
                    && principal == typeof(CareTaskCompletionDataset)
                    && prop0 == nameof(CareTaskCompletionProjectionHead.CareTaskId)
                    && prop1 == nameof(CareTaskCompletionProjectionHead.ActiveDatasetId))
                || (dependent == typeof(CareTaskCompletionProjectionPhoto)
                    && principal == typeof(CareTaskCompletionProjectionRecord)
                    && prop0 == nameof(CareTaskCompletionProjectionPhoto.DatasetId)
                    && prop1 == nameof(CareTaskCompletionProjectionPhoto.RecordOrdinal))
                || (dependent == typeof(CareTaskCompletionProjectionTextChunk)
                    && principal == typeof(CareTaskCompletionProjectionRecord)
                    && prop0 == nameof(CareTaskCompletionProjectionTextChunk.DatasetId)
                    && prop1 == nameof(CareTaskCompletionProjectionTextChunk.RecordOrdinal));
        }

        return false;
    }
}

[TestFixture]
public sealed class WorkerPortalForeignKeyScopeTests
{
    [Test]
    public void WorkerPortalSecurityRelationships_AllFourteenForeignKeys_ExistAndUseRestrict()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(x => x.UseNetTopologySuite())
            .Options;

        using var dbContext = new ApplicationDbContext(options);
        var model = dbContext.GetService<IDesignTimeModel>().Model;

        var matched = model.GetEntityTypes()
            .SelectMany(e => e.GetForeignKeys())
            .Where(WorkerPortalForeignKeyScope.IsWorkerPortalSecurityRelationship)
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(matched, Has.Count.EqualTo(18),
                "Exactly 18 Worker Portal security authority, completion projection, and worker photo binding foreign keys must be scoped.");
            Assert.That(matched.All(fk => fk.DeleteBehavior == DeleteBehavior.Restrict), Is.True,
                "All 18 Worker Portal security authority, completion projection, and worker photo binding foreign keys must use DeleteBehavior.Restrict.");
        });
    }
}
