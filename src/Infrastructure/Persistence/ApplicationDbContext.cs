using HQSCare.Application.Common.Interfaces;
#if !NAME_KEY_DROP
using HQSCare.Domain.Common;
#endif
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence.Models;
using HQSCare.Infrastructure.Persistence.Services;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence;

public class ApplicationDbContext : DbContext
{
    private readonly NormalizedNameKeyWriter _nameKeyWriter = new();

    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
    {
        ChangeTracker.Tracked += _nameKeyWriter.OnTracked;
    }

    public DbSet<User> Users => Set<User>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<FruitType> FruitTypes => Set<FruitType>();

#if !NAME_KEY_DROP
    internal HashSet<Guid> FruitTypeInsertsWithoutCodeDisclosure { get; } = [];
#endif

    public DbSet<Variety> Varieties => Set<Variety>();

#if !NAME_KEY_DROP
    internal HashSet<Guid> VarietyInsertsWithoutCodeDisclosure { get; } = [];

    internal HashSet<BaseEntity> CatalogInsertsWithExplicitCode { get; } = new(ReferenceEqualityComparer.Instance);
#endif

    internal ISpatialTransactionScope? ActiveSpatialTransaction { get; set; }

    public DbSet<Unit> Units => Set<Unit>();

    public DbSet<InputProduct> InputProducts => Set<InputProduct>();

    public DbSet<MemberOrchard> MemberOrchards => Set<MemberOrchard>();

    public DbSet<Zone> Zones => Set<Zone>();

    public DbSet<PlantingRow> PlantingRows => Set<PlantingRow>();

    public DbSet<PlantPosition> PlantPositions => Set<PlantPosition>();

    public DbSet<OrchardLayoutVersion> OrchardLayoutVersions => Set<OrchardLayoutVersion>();

    public DbSet<Plant> Plants => Set<Plant>();

    public DbSet<Attachment> Attachments => Set<Attachment>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<ChangeHistory> ChangeHistories => Set<ChangeHistory>();

    public DbSet<SecurityOperation> SecurityOperations => Set<SecurityOperation>();

    public DbSet<SecurityOperationEvent> SecurityOperationEvents => Set<SecurityOperationEvent>();

    public DbSet<InventoryItem> InventoryItems => Set<InventoryItem>();

    public DbSet<InventoryMovement> InventoryMovements => Set<InventoryMovement>();

    public DbSet<OperationalExpense> OperationalExpenses => Set<OperationalExpense>();

    public DbSet<VarietyLifecycle> VarietyLifecycles => Set<VarietyLifecycle>();

    public DbSet<ProtocolAdoption> ProtocolAdoptions => Set<ProtocolAdoption>();

    public DbSet<ProtocolOrchardScope> ProtocolOrchardScopes => Set<ProtocolOrchardScope>();

    public DbSet<LifecycleStage> LifecycleStages => Set<LifecycleStage>();

    public DbSet<SeasonalStage> SeasonalStages => Set<SeasonalStage>();

    public DbSet<CareAction> CareActions => Set<CareAction>();

    public DbSet<CropSeason> CropSeasons => Set<CropSeason>();

    public DbSet<SeasonalCarePlan> SeasonalCarePlans => Set<SeasonalCarePlan>();

    public DbSet<CropSeasonStage> CropSeasonStages => Set<CropSeasonStage>();

    public DbSet<CarePlanAdjustment> CarePlanAdjustments => Set<CarePlanAdjustment>();

    public DbSet<ExpectedCare> ExpectedCares => Set<ExpectedCare>();

    public DbSet<StageReview> StageReviews => Set<StageReview>();

    public DbSet<PasswordResetCoordination> PasswordResetCoordinations => Set<PasswordResetCoordination>();

    public DbSet<PasswordResetDelivery> PasswordResetDeliveries => Set<PasswordResetDelivery>();

    public DbSet<Worker> Workers => Set<Worker>();

    public DbSet<WorkerSecurityRoot> WorkerSecurityRoots => Set<WorkerSecurityRoot>();

    public DbSet<WorkerTaskSecurityState> WorkerTaskSecurityStates => Set<WorkerTaskSecurityState>();

    public DbSet<WorkerPortalSession> WorkerPortalSessions => Set<WorkerPortalSession>();

    public DbSet<WorkerRejoinAdmissionReservation> WorkerRejoinAdmissionReservations =>
        Set<WorkerRejoinAdmissionReservation>();

    public DbSet<WorkerRejoinRequest> WorkerRejoinRequests => Set<WorkerRejoinRequest>();

    public DbSet<CareTask> CareTasks => Set<CareTask>();

    public DbSet<CareTaskPlant> CareTaskPlants => Set<CareTaskPlant>();

    public DbSet<CareTaskWorker> CareTaskWorkers => Set<CareTaskWorker>();

    public DbSet<TaskResource> TaskResources => Set<TaskResource>();

    public DbSet<ProgressUpdate> ProgressUpdates => Set<ProgressUpdate>();

    public DbSet<InspectionResult> InspectionResults => Set<InspectionResult>();

    public DbSet<Finding> Findings => Set<Finding>();

    public DbSet<FindingObservation> FindingObservations => Set<FindingObservation>();

    public DbSet<HarvestGrade> HarvestGrades => Set<HarvestGrade>();

    public DbSet<HarvestRecord> HarvestRecords => Set<HarvestRecord>();

    public DbSet<PhiEvidenceDocument> PhiEvidenceDocuments => Set<PhiEvidenceDocument>();

    public DbSet<PhiEvidenceRevision> PhiEvidenceRevisions => Set<PhiEvidenceRevision>();

    internal HashSet<HarvestRecord> PendingHarvestCorrections { get; } = new(ReferenceEqualityComparer.Instance);
    internal Guid? CarePlanTransactionId { get; set; }

    public DbSet<HarvestGradeQuantity> HarvestGradeQuantities => Set<HarvestGradeQuantity>();

    public DbSet<RevenueTransaction> RevenueTransactions => Set<RevenueTransaction>();

    public DbSet<SeasonProductionSummary> SeasonProductionSummaries => Set<SeasonProductionSummary>();

    public DbSet<SeasonProductionSummaryGrades> SeasonProductionSummaryGrades => Set<SeasonProductionSummaryGrades>();

    public DbSet<InputCampaign> InputCampaigns => Set<InputCampaign>();

    public DbSet<CampaignItem> CampaignItems => Set<CampaignItem>();

    public DbSet<InputDemand> InputDemands => Set<InputDemand>();

    public DbSet<SupplierDelivery> SupplierDeliveries => Set<SupplierDelivery>();

    public DbSet<SupplierDeliveryLine> SupplierDeliveryLines => Set<SupplierDeliveryLine>();

    public DbSet<InputHandover> InputHandovers => Set<InputHandover>();

    public DbSet<InputHandoverLine> InputHandoverLines => Set<InputHandoverLine>();

    public DbSet<OutputContract> OutputContracts => Set<OutputContract>();

    public DbSet<ContractItem> ContractItems => Set<ContractItem>();

    public DbSet<OrchardSupplyRequest> OrchardSupplyRequests => Set<OrchardSupplyRequest>();

    public DbSet<SupplyRequestItem> SupplyRequestItems => Set<SupplyRequestItem>();

    public DbSet<OutputCommitment> OutputCommitments => Set<OutputCommitment>();

    public DbSet<ContractAllocation> ContractAllocations => Set<ContractAllocation>();

    public DbSet<SupplementaryRequest> SupplementaryRequests => Set<SupplementaryRequest>();

    public DbSet<CommitmentAdjustmentRequest> CommitmentAdjustmentRequests => Set<CommitmentAdjustmentRequest>();

    public DbSet<BuyerShipment> BuyerShipments => Set<BuyerShipment>();

    public DbSet<BuyerShipmentLine> BuyerShipmentLines => Set<BuyerShipmentLine>();

    public DbSet<BuyerReturn> BuyerReturns => Set<BuyerReturn>();

    public DbSet<BuyerReturnLine> BuyerReturnLines => Set<BuyerReturnLine>();

    public DbSet<ContractDeliveryTranche> ContractDeliveryTranches => Set<ContractDeliveryTranche>();

    public DbSet<ContractDocumentRemoval> ContractDocumentRemovals => Set<ContractDocumentRemoval>();

    public DbSet<SettlementStatement> SettlementStatements => Set<SettlementStatement>();

    public DbSet<SettlementLine> SettlementLines => Set<SettlementLine>();

    public DbSet<SettlementDeduction> SettlementDeductions => Set<SettlementDeduction>();

    public DbSet<DeliveryLot> DeliveryLots => Set<DeliveryLot>();
    public DbSet<ContractAmendment> ContractAmendments => Set<ContractAmendment>();

    public DbSet<CareTaskCompletionDataset> CareTaskCompletionDatasets => Set<CareTaskCompletionDataset>();

    public DbSet<CareTaskCompletionProjectionHead> CareTaskCompletionProjectionHeads =>
        Set<CareTaskCompletionProjectionHead>();

    public DbSet<CareTaskCompletionProjectionRecord> CareTaskCompletionProjectionRecords =>
        Set<CareTaskCompletionProjectionRecord>();

    public DbSet<CareTaskCompletionProjectionPhoto> CareTaskCompletionProjectionPhotos =>
        Set<CareTaskCompletionProjectionPhoto>();

    public DbSet<CareTaskCompletionProjectionTextChunk> CareTaskCompletionProjectionTextChunks =>
        Set<CareTaskCompletionProjectionTextChunk>();

    public DbSet<TaskPhotoUploadReservation> TaskPhotoUploadReservations =>
        Set<TaskPhotoUploadReservation>();

    public DbSet<StorageVolumeAccounting> StorageVolumeAccountings =>
        Set<StorageVolumeAccounting>();

    public DbSet<DailyStorageIngestionLedger> DailyStorageIngestionLedgers =>
        Set<DailyStorageIngestionLedger>();

    public DbSet<WorkerPhotoBinding> WorkerPhotoBindings =>
        Set<WorkerPhotoBinding>();

    internal DbSet<StagedUpload> StagedUploads => Set<StagedUpload>();

    internal DbSet<Fe02NotificationJob> Fe02NotificationJobs => Set<Fe02NotificationJob>();

    internal DbSet<Fe02NotificationRecipient> Fe02NotificationRecipients => Set<Fe02NotificationRecipient>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        CareTaskCompletionWriteGuard.PrepareAndValidate(this);
        var names = _nameKeyWriter.Prepare(this);
        var count = base.SaveChanges(acceptAllChangesOnSuccess);
        if (acceptAllChangesOnSuccess)
        {
            _nameKeyWriter.RecordSavedNames(names);
        }

        return count;
    }

    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        CareTaskCompletionWriteGuard.PrepareAndValidate(this);
        var names = _nameKeyWriter.Prepare(this);
        var count = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (acceptAllChangesOnSuccess)
        {
            _nameKeyWriter.RecordSavedNames(names);
        }

        return count;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
    }
}
