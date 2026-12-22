using System.Text.Json;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace HQSCare.Infrastructure.Persistence.Configurations;

internal sealed class CareTaskConfiguration : IEntityTypeConfiguration<CareTask>
{
    internal const string PlanGeneratedOccurrenceIndex = "UX_CareTasks_PlanGeneratedOccurrence";

    public void Configure(EntityTypeBuilder<CareTask> builder)
    {
        builder.ToTable("CareTasks", t =>
        {
            t.HasCheckConstraint("CK_CareTasks_TaskType", "[TaskType] IN ('RoutineCare', 'Corrective')");
            t.HasCheckConstraint("CK_CareTasks_TargetScope", "[TargetScope] IN ('Zone', 'Row', 'Plant', 'SpecificPlants')");
            t.HasCheckConstraint("CHK_CareTasks_TargetScope",
                "[Status] = 'PendingScheduling' OR " +
                "([TargetScope] = 'Zone' AND [TargetZoneId] IS NOT NULL AND [TargetRowId] IS NULL AND [TargetPlantId] IS NULL) OR " +
                "([TargetScope] = 'Row' AND [TargetRowId] IS NOT NULL AND [TargetZoneId] IS NULL AND [TargetPlantId] IS NULL) OR " +
                "([TargetScope] = 'Plant' AND [TargetPlantId] IS NOT NULL AND [TargetZoneId] IS NULL AND [TargetRowId] IS NULL) OR " +
                "([TargetScope] = 'SpecificPlants' AND [TargetZoneId] IS NOT NULL AND [TargetRowId] IS NULL AND [TargetPlantId] IS NULL)");
            t.HasCheckConstraint("CK_CareTasks_ExecutionMethod", "[ExecutionMethod] IN ('Personal', 'Worker')");
            t.HasCheckConstraint("CK_CareTasks_Status", "[Status] IN ('Scheduled', 'InProgress', 'Completed', 'Verified', 'Cancelled', 'PendingScheduling')");
            t.HasCheckConstraint("CK_CareTasks_SchedulingDetails",
                "([Status] = 'PendingScheduling' AND [IsPlanGenerated] = 1 AND [ExecutionDate] IS NULL AND [ExecutionMethod] IS NULL AND [TargetScope] IS NULL " +
                "AND [TargetZoneId] IS NULL AND [TargetRowId] IS NULL AND [TargetPlantId] IS NULL) OR " +
                "([Status] <> 'PendingScheduling' AND [ExecutionDate] IS NOT NULL AND [ExecutionMethod] IS NOT NULL AND [TargetScope] IS NOT NULL)");
            t.HasCheckConstraint("CK_CareTasks_PlanGeneratedSource",
                "[IsPlanGenerated] = 0 OR ([TaskType] = 'RoutineCare' AND [CropSeasonId] IS NOT NULL AND [CropSeasonStageId] IS NOT NULL " +
                "AND [ExpectedCareId] IS NOT NULL AND [ExpectedCareOccurrenceNumber] IS NOT NULL AND [ExpectedCareOccurrenceNumber] > 0)");
            t.HasCheckConstraint("CK_CareTasks_TotalLaborCost_NonNegative", "[TotalLaborCost] IS NULL OR [TotalLaborCost] >= 0");
            t.HasCheckConstraint("CK_CareTasks_CycleIntervalDays_Positive", "[CycleIntervalDays] IS NULL OR [CycleIntervalDays] > 0");
            t.HasCheckConstraint("CK_CareTasks_CompletionRevision_NonNegative", "[CompletionRevision] >= 0 AND [CompletionRevision] <= 9007199254740991");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.MemberOrchardId)
            .IsRequired();

        builder.Property(x => x.CropSeasonId);

        builder.Property(x => x.TaskType)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.TargetScope)
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(x => x.TargetZoneId);
        builder.Property(x => x.TargetRowId);
        builder.Property(x => x.TargetPlantId);
        builder.Property(x => x.ExpectedCareId);
        builder.Property(x => x.CropSeasonStageId);
        builder.Property(x => x.FindingId);

        builder.Property(x => x.ExecutionDate)
            .HasColumnType("date");

        builder.Property(x => x.WorkInstructions)
            .HasColumnType("nvarchar(max)");

        builder.Property(x => x.Notes)
            .HasMaxLength(1000);

        builder.Property(x => x.ExecutionMethod)
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(x => x.IsPlanGenerated)
            .HasDefaultValue(false);

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(CareTaskStatus.Scheduled)
            .IsRequired();

        builder.Property(x => x.StartedAt)
            .HasColumnType("datetimeoffset");

        builder.Property(x => x.CompletedAt)
            .HasColumnType("datetimeoffset");

        builder.Property(x => x.VerifiedAt)
            .HasColumnType("datetimeoffset");

        builder.Property(x => x.VerifiedByUserId);

        builder.Property(x => x.ReworkReason)
            .HasMaxLength(500);

        builder.Property(x => x.CancellationReason)
            .HasMaxLength(500);

        builder.Property(x => x.ChosenTreatment)
            .HasMaxLength(500);

        builder.Property(x => x.InvitationTokenHash)
            .HasMaxLength(128);

        builder.Property(x => x.InvitationProtectedToken)
            .HasColumnType("nvarchar(max)");

        builder.Property(x => x.IsInvitationActive)
            .HasDefaultValue(false)
            .IsRequired();

        var payloadConverter = new ValueConverter<TaskCompletionPayload?, string?>(
            v => ToJson(v),
            v => FromJson(v));

        var payloadComparer = new ValueComparer<TaskCompletionPayload?>(
            (c1, c2) => (c1 == null && c2 == null) || (c1 != null && c2 != null && c1.Equals(c2)),
            c => c == null ? 0 : c.GetHashCode(),
            c => c == null ? null : c.DeepCopy());

        builder.Property(x => x.CompletionPayload)
            .HasColumnType("nvarchar(max)")
            .HasConversion(payloadConverter)
            .Metadata.SetValueComparer(payloadComparer);

        builder.Property(x => x.CompletionRevision)
            .HasDefaultValue(0L)
            .IsRequired();

        builder.Ignore(x => x.CurrentCompletion);
        builder.Ignore(x => x.CompletionHistory);

        builder.Property(x => x.TotalLaborCost)
            .HasPrecision(18, 2);

        builder.Property(x => x.LaborCostNote)
            .HasMaxLength(CareTask.MaxLaborCostNoteLength);

        builder.Property(x => x.CycleIntervalDays);

        builder.Property(x => x.NextExpectedDate)
            .HasColumnType("date");

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => x.MemberOrchardId);
        builder.HasIndex(x => x.CropSeasonId);
        builder.HasIndex(x => x.TargetZoneId);
        builder.HasIndex(x => x.TargetRowId);
        builder.HasIndex(x => x.TargetPlantId);
        builder.HasIndex(x => x.ExpectedCareId);
        builder.HasIndex(x => x.CropSeasonStageId);
        builder.HasIndex(x => x.FindingId);
        builder.HasIndex(x => x.VerifiedByUserId);
        builder.HasIndex(x => x.ExecutionDate);
        builder.HasIndex(x => new { x.ExpectedCareId, x.ExpectedCareOccurrenceNumber })
            .IsUnique()
            .HasDatabaseName(PlanGeneratedOccurrenceIndex)
            .HasFilter("[IsPlanGenerated] = 1 AND [ExpectedCareId] IS NOT NULL AND [ExpectedCareOccurrenceNumber] IS NOT NULL");

        builder.HasIndex(x => x.InvitationTokenHash)
            .IsUnique()
            .HasFilter("[InvitationTokenHash] IS NOT NULL")
            .HasDatabaseName("IX_CareTasks_InvitationTokenHash");

        builder.HasOne(x => x.MemberOrchard)
            .WithMany()
            .HasForeignKey(x => x.MemberOrchardId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.CropSeason)
            .WithMany()
            .HasForeignKey(x => x.CropSeasonId)
            .OnDelete(DeleteBehavior.SetNull)
            .IsRequired(false);

        builder.HasOne(x => x.CropSeasonStage)
            .WithMany()
            .HasForeignKey(x => x.CropSeasonStageId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);

        builder.HasOne(x => x.ExpectedCare)
            .WithMany()
            .HasForeignKey(x => x.ExpectedCareId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);

        builder.HasOne(x => x.Finding)
            .WithMany()
            .HasForeignKey(x => x.FindingId)
            .OnDelete(DeleteBehavior.SetNull)
            .IsRequired(false);

        builder.HasOne(x => x.TargetZone)
            .WithMany()
            .HasForeignKey(x => x.TargetZoneId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);

        builder.HasOne(x => x.TargetRow)
            .WithMany()
            .HasForeignKey(x => x.TargetRowId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);

        builder.HasOne(x => x.TargetPlant)
            .WithMany()
            .HasForeignKey(x => x.TargetPlantId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);

        builder.HasOne(x => x.VerifiedByUser)
            .WithMany()
            .HasForeignKey(x => x.VerifiedByUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired(false);

        builder.HasMany(x => x.TargetPlants)
            .WithOne(x => x.CareTask)
            .HasForeignKey(x => x.CareTaskId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.AssignedWorkers)
            .WithOne(x => x.CareTask)
            .HasForeignKey(x => x.CareTaskId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Resources)
            .WithOne(x => x.CareTask)
            .HasForeignKey(x => x.CareTaskId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.ProgressUpdates)
            .WithOne(x => x.CareTask)
            .HasForeignKey(x => x.CareTaskId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    private static string? ToJson(TaskCompletionPayload? payload)
    {
        if (payload is null || payload.IsEmpty)
        {
            return null;
        }

        var dto = new SerializedPayloadDto(
            payload.Current is null
                ? null
                : new SerializedRecordDto(
                    payload.Current.CompletedAt,
                    payload.Current.CompletedByWorkerId,
                    payload.Current.CompletionNotes,
                    payload.Current.PhotoAttachmentIds.ToArray(),
                    payload.Current.ReworkReason,
                    payload.Current.ReworkRequestedAt,
                    payload.Current.ReworkRequestedByUserId),
            payload.History.Select(r => new SerializedRecordDto(
                r.CompletedAt,
                r.CompletedByWorkerId,
                r.CompletionNotes,
                r.PhotoAttachmentIds.ToArray(),
                r.ReworkReason,
                r.ReworkRequestedAt,
                r.ReworkRequestedByUserId)).ToArray());

        return JsonSerializer.Serialize(dto);
    }

    private static TaskCompletionPayload? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        var dto = JsonSerializer.Deserialize<SerializedPayloadDto>(json);
        if (dto is null)
        {
            return null;
        }

        var current = dto.Current is null
            ? null
            : TaskCompletionRecord.Restore(
                dto.Current.CompletedAt,
                dto.Current.CompletedByWorkerId,
                dto.Current.CompletionNotes,
                dto.Current.PhotoAttachmentIds,
                dto.Current.ReworkReason,
                dto.Current.ReworkRequestedAt,
                dto.Current.ReworkRequestedByUserId);

        var history = dto.History?.Select(r => TaskCompletionRecord.Restore(
            r.CompletedAt,
            r.CompletedByWorkerId,
            r.CompletionNotes,
            r.PhotoAttachmentIds,
            r.ReworkReason,
            r.ReworkRequestedAt,
            r.ReworkRequestedByUserId)).ToList();

        return new TaskCompletionPayload(current, history);
    }

    private sealed record SerializedRecordDto(
        DateTimeOffset CompletedAt,
        Guid? CompletedByWorkerId,
        string? CompletionNotes,
        Guid[] PhotoAttachmentIds,
        string? ReworkReason,
        DateTimeOffset? ReworkRequestedAt,
        Guid? ReworkRequestedByUserId);

    private sealed record SerializedPayloadDto(
        SerializedRecordDto? Current,
        SerializedRecordDto[] History);
}
