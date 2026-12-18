using System.Linq.Expressions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.PhiEvidence;
using HQSCare.Application.Features.PhiEvidence.Common;
using HQSCare.Application.Features.PhiEvidence.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class PhiEvidenceReadService(ApplicationDbContext context) : IPhiEvidenceQueries
{
    private static readonly Expression<Func<PhiEvidenceDocument, PhiEvidenceItemResponse>> Item = document =>
        new PhiEvidenceItemResponse(document.Id, document.CropSeasonId, document.ZoneId, document.VarietyId, document.Kind,
            document.DeliveryLotId, document.InputProductId, document.TaskResourceId, document.CurrentVersion, document.CurrentStatus);

    public Task<PhiEvidenceScope?> FindScopeAsync(Guid cropSeasonId, Guid? ownerId, CancellationToken ct) =>
        context.CropSeasons.AsNoTracking()
            .Where(season => season.Id == cropSeasonId && season.Zone != null && season.Zone.MemberOrchard != null
                && (!ownerId.HasValue || season.Zone.MemberOrchard.OwnerId == ownerId))
            .Select(season => new PhiEvidenceScope(season.Id, season.ZoneId, season.Zone!.MemberOrchardId, season.VarietyId, season.StartDate))
            .SingleOrDefaultAsync(ct);

    public async Task<PaginatedList<PhiEvidenceItemResponse>> GetPageAsync(Guid cropSeasonId, int pageNumber, int pageSize, CancellationToken ct)
    {
        var query = context.PhiEvidenceDocuments.AsNoTracking().Where(document => document.CropSeasonId == cropSeasonId);
        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(document => document.Id)
            .Skip((pageNumber - 1) * pageSize).Take(pageSize).Select(Item).ToListAsync(ct);
        return new PaginatedList<PhiEvidenceItemResponse>(items, count, pageNumber, pageSize);
    }

    public async Task<PhiEvidenceDetailResponse?> GetDetailAsync(Guid cropSeasonId, Guid evidenceId, CancellationToken ct)
    {
        var row = await context.PhiEvidenceDocuments.AsNoTracking().AsSingleQuery()
            .Where(document => document.Id == evidenceId && document.CropSeasonId == cropSeasonId)
            .Select(document => new
            {
                Evidence = new PhiEvidenceItemResponse(document.Id, document.CropSeasonId, document.ZoneId, document.VarietyId, document.Kind,
                    document.DeliveryLotId, document.InputProductId, document.TaskResourceId, document.CurrentVersion, document.CurrentStatus),
                document.RowVersion,
                Revisions = context.PhiEvidenceRevisions
                    .Where(revision => revision.DocumentId == document.Id && revision.Version <= document.CurrentVersion)
                    .OrderBy(revision => revision.Version)
                    .Select(revision => new PhiEvidenceRevisionResponse(
                        revision.Id, revision.Version, revision.Date, revision.EndDate, revision.SourceReference, revision.SourceContent,
                        revision.Reason, revision.LabelEvidenceRevisionId, revision.RegistrationCode, revision.RegistrationVersion,
                        revision.ApplicationUse, revision.ApplicationMethod, revision.Dose, revision.MinimumDose, revision.MaximumDose, revision.DoseUnit,
                        revision.PreHarvestIntervalDays, revision.ReEntryIntervalHours, revision.Status, revision.SubmittedBy, revision.SubmittedAt,
                        revision.ReviewedBy, revision.ReviewedAt, revision.ReviewReason))
                    .ToList()
            })
            .SingleOrDefaultAsync(ct);
        return row is null ? null : new PhiEvidenceDetailResponse(row.Evidence, Convert.ToBase64String(row.RowVersion), row.Revisions);
    }

    public Task LockRegionAsync(Guid zoneId, CancellationToken ct) => PhiEvidenceRegionLock.AcquireIfInTransactionAsync(context, zoneId, ct);

    public Task<bool> HasProductAsync(Guid inputProductId, CancellationToken ct) =>
        context.InputProducts.IgnoreQueryFilters().AnyAsync(product => product.Id == inputProductId, ct);

    public async Task<bool> CanSubstituteLotHarvestAsync(PhiEvidenceScope scope, Guid lotId, DateOnly harvestDate, CancellationToken ct)
    {
        var deliveryDate = await context.DeliveryLots.AsNoTracking()
            .Where(lot => lot.Id == lotId && lot.CropSeasonId == scope.CropSeasonId
                && lot.ZoneId == scope.ZoneId && lot.MemberOrchardId == scope.OrchardId && lot.HarvestRecordId == null)
            .Select(lot => (DateOnly?)lot.DeliveryDate)
            .SingleOrDefaultAsync(ct);
        return deliveryDate is not null && harvestDate <= deliveryDate.Value;
    }

    public async Task<bool> MatchesResourceAsync(
        PhiEvidenceScope scope,
        Guid resourceId,
        Guid? inputProductId,
        bool declaresNonPesticide,
        CancellationToken ct)
    {
        var resource = await context.TaskResources.IgnoreQueryFilters().AsNoTracking()
            .Where(candidate => candidate.Id == resourceId && candidate.CareTask != null
                && candidate.CareTask.MemberOrchardId == scope.OrchardId
                && (candidate.CareTask.CropSeasonId == null || candidate.CareTask.CropSeasonId == scope.CropSeasonId)
                && candidate.InventoryItem != null && candidate.InventoryItem.ItemType == InventoryItemType.ConsumableMaterial
                && candidate.InventoryItem.InputProductId == inputProductId)
            .Select(PhiTaskResourceProjection.Select)
            .SingleOrDefaultAsync(ct);
        return resource is not null && resource.Affects(scope.ZoneId)
            && (!declaresNonPesticide || (resource.HasExecutionEvidence && !resource.HasCatalogPesticideSignal));
    }

    public Task<bool> HasResourceEvidenceAsync(Guid zoneId, Guid taskResourceId, PhiEvidenceKind kind, CancellationToken ct) =>
        context.PhiEvidenceDocuments.AnyAsync(document =>
            document.ZoneId == zoneId && document.TaskResourceId == taskResourceId && document.Kind == kind, ct);

    public Task<bool> MatchesLabelRevisionAsync(PhiEvidenceScope scope, Guid revisionId, Guid inputProductId, CancellationToken ct) =>
        context.PhiEvidenceRevisions.AnyAsync(revision => revision.Id == revisionId
            && revision.Document != null && revision.Document.Kind == PhiEvidenceKind.LabelBasis
            && revision.Document.CropSeasonId == scope.CropSeasonId && revision.Document.ZoneId == scope.ZoneId
            && revision.Document.VarietyId == scope.VarietyId && revision.Document.InputProductId == inputProductId, ct);
}

internal sealed record PhiTaskResourceProjection(
    Guid ResourceId,
    Guid TaskId,
    Guid OrchardId,
    Guid? SeasonZoneId,
    Guid? ProductId,
    bool HasExecutionEvidence,
    Guid? TargetZoneId,
    Guid? TargetRowZoneId,
    Guid? TargetPlantZoneId,
    IReadOnlyList<Guid> TargetPlantZoneIds,
    string? CatalogCategory,
    string? CatalogRegistration,
    bool CatalogHasRestrictions)
{
    public bool Affects(Guid zoneId) => TargetZoneId == zoneId || TargetRowZoneId == zoneId
        || TargetPlantZoneId == zoneId || TargetPlantZoneIds.Contains(zoneId)
        || (IsRegionUnspecified && SeasonZoneId == zoneId);

    public bool IsRegionUnspecified => TargetZoneId is null && TargetRowZoneId is null
        && TargetPlantZoneId is null && TargetPlantZoneIds.Count == 0;

    public bool HasCatalogPesticideSignal => CatalogHasRestrictions || !string.IsNullOrWhiteSpace(CatalogRegistration)
        || (CatalogCategory is { } category && (category.Contains("pesticide", StringComparison.OrdinalIgnoreCase)
            || category.Contains("fungicide", StringComparison.OrdinalIgnoreCase)
            || category.Contains("herbicide", StringComparison.OrdinalIgnoreCase)
            || category.Contains("insecticide", StringComparison.OrdinalIgnoreCase)
            || category.Contains("thuốc", StringComparison.OrdinalIgnoreCase)));

    public static Expression<Func<TaskResource, PhiTaskResourceProjection>> Select { get; } = resource =>
        new PhiTaskResourceProjection(resource.Id, resource.CareTaskId, resource.CareTask!.MemberOrchardId,
            resource.CareTask.CropSeason == null ? null : resource.CareTask.CropSeason.ZoneId, resource.InventoryItem!.InputProductId,
            resource.ActualQuantityUsed > 0 || resource.CareTask!.Status == CareTaskStatus.Verified
                || resource.CareTask.Status == CareTaskStatus.Completed || resource.CareTask.CompletedAt != null
                || resource.CareTask.TargetPlants.Any(target => target.TreatedAt != null),
            resource.CareTask!.TargetZoneId,
            resource.CareTask.TargetRow == null ? null : resource.CareTask.TargetRow.ZoneId,
            resource.CareTask.TargetPlant == null || resource.CareTask.TargetPlant.PlantPosition == null
                || resource.CareTask.TargetPlant.PlantPosition.PlantingRow == null
                ? null : resource.CareTask.TargetPlant.PlantPosition.PlantingRow.ZoneId,
            resource.CareTask.TargetPlants
                .Where(target => target.Plant != null && target.Plant.PlantPosition != null && target.Plant.PlantPosition.PlantingRow != null)
                .Select(target => target.Plant!.PlantPosition!.PlantingRow!.ZoneId).ToList(),
            resource.InventoryItem.InputProduct == null ? null : resource.InventoryItem.InputProduct.Category,
            resource.InventoryItem.InputProduct == null ? null : resource.InventoryItem.InputProduct.RegistrationCode,
            resource.InventoryItem.InputProduct != null && (resource.InventoryItem.InputProduct.PreHarvestIntervalDays != 0
                || resource.InventoryItem.InputProduct.ReEntryIntervalHours != 0));
}
