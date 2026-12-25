namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private static readonly Lazy<OpenApiErrorMappingRegistry> _instanceHolder =
        new(() => new OpenApiErrorMappingRegistry());

    public static OpenApiErrorMappingRegistry Instance => _instanceHolder.Value;

    private readonly Dictionary<(Type ControllerType, string ActionMethodName), OperationMappingDefinition> _mappings = new();

    public IReadOnlyDictionary<(Type ControllerType, string ActionMethodName), OperationMappingDefinition> Mappings => _mappings;

    private OpenApiErrorMappingRegistry()
    {
        RegisterAll();
    }

    private void RegisterAll()
    {
        RegisterAuth();
        RegisterAccount();
        RegisterUsers();
        RegisterCropCatalog();
        RegisterFruitTypes();
        RegisterVarieties();
        RegisterUnits();
        RegisterInputProducts();
        RegisterVarietyLifecycles();
        RegisterMemberOrchards();
        RegisterOrchards();
        RegisterOrchardMap();
        RegisterPlantingRows();
        RegisterPlantPositions();
        RegisterPlants();
        RegisterCropSeasons();
        RegisterCropSeasonResults();
        RegisterPhiEvidence();
        RegisterCareTasks();
        RegisterInspections();
        RegisterFindings();
        RegisterWorkerPortal();
        RegisterHarvestGrades();
        RegisterHarvestRecords();
        RegisterInventoryItems();
        RegisterMaterialConsumption();
        RegisterOperationalExpenses();
        RegisterOperationalCostSummary();
        RegisterInputCampaigns();
        RegisterInputDemands();
        RegisterSupplierDeliveries();
        RegisterInputHandovers();
        RegisterCoordinationDocuments();
        RegisterOutputContracts();
        RegisterContractDocumentUploads();
        RegisterSupplyRequests();
        RegisterSupplementaryRequests();
        RegisterCommitments();
        RegisterContractCommitments();
        RegisterAllocations();
        RegisterDeliveryLots();
        RegisterGradeSuggestions();
        RegisterOfferResponses();
        RegisterBuyerShipments();
        RegisterSettlementStatements();
        RegisterSupplyCapacity();
        RegisterFulfillment();
        RegisterOrchardSupplyContributions();
        RegisterDashboards();
        RegisterReports();
        RegisterNotifications();
    }

    public void ForAction<TController>(
        string actionMethodName,
        string expectedOperationId,
        Action<OperationMappingDefinition> configure)
    {
        var def = new OperationMappingDefinition(typeof(TController), actionMethodName, expectedOperationId);
        configure(def);
        _mappings[(typeof(TController), actionMethodName)] = def;
    }

    public OperationMappingDefinition? FindMapping(Type controllerType, string actionMethodName)
    {
        if (_mappings.TryGetValue((controllerType, actionMethodName), out var mapping))
        {
            return mapping;
        }

        return null;
    }
}
