using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Allocations;
using HQSCare.Application.Features.CareSchedule;
using HQSCare.Application.Features.CareTasks;
using HQSCare.Application.Features.Commitments;
using HQSCare.Application.Features.CropCatalog;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.Dashboards;
using HQSCare.Application.Features.DeliveryLots;
using HQSCare.Application.Features.Findings;
using HQSCare.Application.Features.FruitTypes;
using HQSCare.Application.Features.Fulfillment;
using HQSCare.Application.Features.HarvestGrades;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Application.Features.InputCoordination;
using HQSCare.Application.Features.InputProducts;
using HQSCare.Application.Features.InputProducts.Common;
using HQSCare.Application.Features.Inspections;
using HQSCare.Application.Features.InventoryItems;
using HQSCare.Application.Features.MaterialConsumption;
using HQSCare.Application.Features.MemberOrchards;
using HQSCare.Application.Features.Notifications;
using HQSCare.Application.Features.OfferResponses;
using HQSCare.Application.Features.OperationalCostSummaries;
using HQSCare.Application.Features.OperationalExpenses;
using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.ProtocolCompliance;
using HQSCare.Application.Features.SeasonProductionSummaries;
using HQSCare.Application.Features.SupplementaryRequests;
using HQSCare.Application.Features.SupplyRequests;
using HQSCare.Application.Features.Units;
using HQSCare.Application.Features.Users;
using HQSCare.Application.Features.Varieties;
using HQSCare.Application.Features.VarietyLifecycles;
using HQSCare.Application.Features.VarietyLifecycles.Queries.PreviewProtocol;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Application.Features.BuyerShipments;
using HQSCare.Application.Features.Settlements;
using HQSCare.Application.Features.SupplyCapacity;
using HQSCare.Infrastructure.Persistence.Repositories;
using HQSCare.Infrastructure.Persistence.Services;
using HQSCare.Infrastructure.Security;
using HQSCare.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

namespace HQSCare.Infrastructure;

public static partial class DependencyInjection
{
    private static void AddCoordinationPersistence(IServiceCollection services)
    {
        services.AddScoped<SupplementaryRequestContext>();
        services.AddScoped<ISupplementaryRequestContext>(sp => sp.GetRequiredService<SupplementaryRequestContext>());
        services.AddScoped<ISupplementaryRequestRepository>(sp => sp.GetRequiredService<SupplementaryRequestContext>());
        services.AddScoped<ISupplementaryRequestQueries, SupplementaryRequestQueries>();
        services.AddScoped<IInspectionMutationContext, InspectionMutationContext>();
        services.AddScoped<IDeliveryLotQueries, DeliveryLotQueries>();
        services.AddScoped<IDeliveryMutationContext, DeliveryMutationContext>();
        services.AddScoped<IContractAllocationRepository, ContractAllocationRepository>();
        services.AddScoped<IAllocationPreviewService, AllocationPreviewService>();
        services.AddScoped<IOfferResponseContext, OfferResponseContext>();
        services.AddScoped<IBuyerShipmentContext, BuyerShipmentContext>();
        services.AddScoped<IContractDocumentStore, ContractDocumentStore>();
        services.AddScoped<ISettlementContext, SettlementContext>();
        services.AddScoped<ISupplyCapacityQueries, SupplyCapacityQueries>();
        services.AddScoped<CommitmentMutationContext>();
        services.AddScoped<ICommitmentMutationContext>(sp => sp.GetRequiredService<CommitmentMutationContext>());
        services.AddScoped<IOutputCommitmentRepository>(sp => sp.GetRequiredService<CommitmentMutationContext>());
        services.AddScoped<ICommitmentQueries, CommitmentQueries>();
        services.AddScoped<ISupplyRequestMutationStore, SupplyRequestMutationStore>();
        services.AddScoped<ISupplyRequestQueries, SupplyRequestQueries>();
        services.AddScoped<IOutputContractQueries, OutputContractQueries>();
        services.AddScoped<ContractAmendmentStore>();
        services.AddScoped<IContractAmendmentStore>(sp => sp.GetRequiredService<ContractAmendmentStore>());
        services.AddScoped<IOutputContractClosureStore, OutputContractClosureStore>();
        services.AddScoped<IFe02NotificationDispatcher, Fe02NotificationDispatcher>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<ISecurityOperationStore, SecurityOperationStore>();
        services.AddScoped<ISecurityOperationDispatcher, SecurityOperationDispatcher>();
        services.AddScoped<SecurityOperationReconciliationQueries>();
        services.AddScoped<RedisSecurityOperationReceipts>();
        services.AddScoped<SecurityOperationReconciler>();
        services.AddScoped<IInputCoordinationRepository, InputCoordinationRepository>();
        services.AddScoped<IInputCoordinationQueries, InputCoordinationQueries>();
        services.AddScoped<ICoordinationDocuments, CoordinationDocuments>();
        services.AddScoped<IExpiredInputCampaigns, ExpiredInputCampaigns>();
        services.AddScoped<IInputCoordinationTransactionManager, InputCoordinationTransactionManager>();
        services.AddScoped<IAuditIpRetentionStore, AuditIpRetentionStore>();
        services.AddScoped<AuditIpRetentionCoordinator>();
    }

    private static void AddCatalogAndOrchardPersistence(IServiceCollection services)
    {
        services.AddScoped<UserRepository>();
        services.AddScoped<IUserRepository>(sp => sp.GetRequiredService<UserRepository>());
        services.AddScoped<IUserQueries>(sp => sp.GetRequiredService<UserRepository>());
        services.AddScoped<IPasswordChangeRequirementQueries>(sp => sp.GetRequiredService<UserRepository>());
        services.AddScoped<IMemberOrchardRepository, MemberOrchardRepository>();
#if !NAME_KEY_DROP
        services.AddScoped<IMemberOrchardLegacyCodes, MemberOrchardRepository>();
#endif
        services.AddScoped<IFruitTypeRepository, FruitTypeRepository>();
#if !NAME_KEY_DROP
        services.AddScoped<IFruitTypeLegacyCodes, FruitTypeRepository>();
#endif
        services.AddScoped<ICropCatalogQueries, CropCatalogQueries>();
        services.AddScoped<ICropCatalogCursor, Security.CropCatalogCursor>();
        services.AddScoped<IFruitTypeQueries, FruitTypeQueries>();
        services.AddScoped<IInputProductRepository, InputProductRepository>();
        services.AddScoped<ProductUnitTransaction>();
        services.AddScoped<IProductUnitTransaction>(provider => provider.GetRequiredService<ProductUnitTransaction>());
        services.AddScoped<IInputProductUnitRepository, InputProductUnitRepository>();
        services.AddScoped<IProductUnitResolver, ProductUnitResolver>();
        services.AddScoped<IInputProductQueries, InputProductQueries>();
        services.AddScoped<IInventoryItemRepository, InventoryItemRepository>();
        services.AddScoped<IInventoryItemQueries, InventoryItemQueries>();
        services.AddScoped<IUnitRepository, UnitRepository>();
        services.AddScoped<IUnitQueries, UnitQueries>();
        services.AddScoped<IVarietyRepository, VarietyRepository>();
#if !NAME_KEY_DROP
        services.AddScoped<IVarietyLegacyCodes, VarietyRepository>();
#endif
        services.AddScoped<IVarietyQueries, VarietyQueries>();
        services.AddScoped<IMemberOrchardQueries, MemberOrchardQueries>();
        services.AddScoped<IChangeHistoryRepository, ChangeHistoryRepository>();
        services.AddScoped<IZoneRepository, ZoneRepository>();
        services.AddScoped<IPlantRepository, PlantRepository>();
        services.AddScoped<ZoneRepository>();
        services.AddScoped<IZoneRepository>(sp => sp.GetRequiredService<ZoneRepository>());
#if !NAME_KEY_DROP
        services.AddScoped<IZoneLegacyCodes>(sp => sp.GetRequiredService<ZoneRepository>());
#endif
        services.AddScoped<IOrchardMapQueries>(sp => sp.GetRequiredService<ZoneRepository>());
        services.AddScoped<PlantRepository>();
        services.AddScoped<IPlantRepository>(sp => sp.GetRequiredService<PlantRepository>());
        services.AddScoped<IPlantQueries>(sp => sp.GetRequiredService<PlantRepository>());
        services.AddScoped<IPlantingRowRepository, PlantingRowRepository>();
#if !NAME_KEY_DROP
        services.AddScoped<IPlantingRowLegacyCodes, PlantingRowRepository>();
#endif
        services.AddScoped<IPlantPositionRepository, PlantPositionRepository>();
        services.AddScoped<IPlantPositionQueries, PlantPositionQueries>();
        services.AddScoped<OrchardLayoutVersionRepository>();
        services.AddScoped<IOrchardLayoutVersionRepository>(sp => sp.GetRequiredService<OrchardLayoutVersionRepository>());
        services.AddScoped<IOrchardLayoutSnapshotService>(sp => sp.GetRequiredService<OrchardLayoutVersionRepository>());
        services.AddSingleton<IGeodeticDistanceCalculator, GeodeticDistanceCalculator>();
        services.AddScoped<IChangeHistoryRepository, ChangeHistoryRepository>();
        services.AddScoped<IOrchardQueries, OrchardQueries>();
        services.AddScoped<ISpatialTransactionManager, SpatialTransactionManager>();
        services.AddScoped<IPublicationTransactionManager, PublicationTransactionManager>();
        services.AddScoped<IStageLockTransactionManager, StageLockTransactionManager>();
        services.AddScoped<IContractTransactionManager, ContractTransactionManager>();
    }

    private static void AddSeasonAndOperationalPersistence(IServiceCollection services)
    {
        services.AddScoped<IOperationalExpenseRepository, OperationalExpenseRepository>();
        services.AddScoped<IOperationalExpenseQueries, OperationalExpenseQueries>();
        services.AddScoped<IOperationalCostSummaryQueries, OperationalCostSummaryQueries>();
        services.AddScoped<IMaterialConsumptionQueries, MaterialConsumptionQueries>();
        services.AddScoped<IVarietyLifecycleRepository, VarietyLifecycleRepository>();
        services.AddScoped<IProtocolOrchardScopeRepository, ProtocolOrchardScopeRepository>();
        services.AddScoped<IVarietyLifecycleQueries, VarietyLifecycleQueries>();
        services.AddScoped<IOpeningLedger, OpeningLedger>();
        services.AddScoped<IProtocolImpactQueries, ProtocolImpactQueries>();
        services.AddScoped<IProtocolAdoptionRepository, ProtocolAdoptionRepository>();
        services.AddScoped<IPhiComplianceQueries, PhiComplianceQueries>();
        services.AddScoped<IPhiDecisionAudit, PhiDecisionAudit>();
        services.AddScoped<PhiAdjustmentDecisionReader>();
        services.AddScoped<IPhiEvidenceRepository, PhiEvidenceRepository>();
        services.AddScoped<HQSCare.Application.Features.PhiEvidence.IPhiEvidenceQueries, PhiEvidenceReadService>();
        services.AddScoped<IProtocolComplianceQueries, ProtocolComplianceQueries>();
        services.AddScoped<HQSCare.Application.Features.Operations.ISeasonOperations, SeasonOperations>();
        services.AddScoped<IDeliveryHoldRepository, DeliveryHoldRepository>();
        services.AddScoped<IDeliveryHoldQueries, DeliveryHoldQueries>();
        services.AddScoped<ICropSeasonRepository, CropSeasonRepository>();
        services.AddScoped<ICropSeasonCloseRepository, CropSeasonRepository>();
        services.AddScoped<ICropSeasonQueries, CropSeasonQueries>();
        services.AddScoped<IAdjustCarePlanContextLoader, AdjustCarePlanContextLoader>();
        services.AddScoped<IPasswordResetRepository, PasswordResetRepository>();
        services.AddScoped<IWorkerRepository, WorkerRepository>();
        services.AddScoped<ICareTaskRepository, CareTaskRepository>();
        services.AddScoped<ICareTaskQueries, CareTaskQueries>();
        services.AddScoped<ICareScheduleQueries, CareScheduleQueries>();
        services.AddScoped<IAttachmentRepository, AttachmentRepository>();
        services.AddScoped<IInspectionResultRepository, InspectionResultRepository>();
        services.AddScoped<IFindingRepository, FindingRepository>();
        services.AddScoped<ICareActionRepository, CareActionRepository>();
        services.AddScoped<IInspectionQueries, InspectionQueries>();
        services.AddScoped<IFindingQueries, FindingQueries>();
        services.AddScoped<IHarvestGradeRepository, HarvestGradeRepository>();
        services.AddScoped<IHarvestGradeQueries, HarvestGradeQueries>();
        services.AddScoped<IHarvestRecordRepository, HarvestRecordRepository>();
        services.AddScoped<IHarvestRecordQueries, HarvestRecordQueries>();
        services.AddScoped<IHarvestUsageQueries, HarvestUsageQueries>();
        services.AddScoped<IRevenueTransactionRepository, RevenueTransactionRepository>();
        services.AddScoped<ISeasonProductionSummaryRepository, SeasonProductionSummaryRepository>();
        services.AddScoped<IOutputContractRepository, OutputContractRepository>();
        services.AddScoped<IFulfillmentQueries, FulfillmentQueries>();
        services.AddScoped<IOrchardSupplyRequestRepository, OrchardSupplyRequestRepository>();
        services.AddScoped<IDeliveryLotRepository, DeliveryLotRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<INotificationQueries, NotificationQueries>();
        services.AddScoped<IRecordDetailQueries, RecordDetailQueries>();
        services.AddScoped<IOrchardDashboardQueries, OrchardDashboardQueries>();
        services.AddScoped<ICooperativeDashboardQueries, CooperativeDashboardQueries>();
        services.AddScoped<CropSeasonFinancialCalculator>();
        services.AddScoped<ISeasonProductionSummaryQueries, SeasonProductionSummaryQueries>();
        services.AddScoped<ISeasonProductionSummaryPublisher, SeasonProductionSummaryPublisher>();
    }
}
