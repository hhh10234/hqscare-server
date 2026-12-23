using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using HQSCare.Api.Controllers;
using HQSCare.Api.Errors;
using HQSCare.Api.OpenApi;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public partial class OpenApiErrorMappingIntegrityTests
{
    // +12: commitment reconfirmation, lot receipt (3), grade suggestions and the 7 OfferResponses operations; +15: shipments, settlement, capacity and schedule; +2: the quotas of a contract and the removal of a document.
    private const int ExpectedMergedOperationCount = 302 + 12 + 15 + 2;
    private static readonly JsonSerializerOptions _serializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly string[] _expectedContentNegotiationProfile = ["common-content-negotiation"];
    private static readonly string[] _expectedPhiEvidenceBodyOperations =
        ["PhiEvidence_Submit", "PhiEvidence_Correct", "PhiEvidence_Review"];

    private static readonly string[] _masterDataMutationKinds =
        ["missing-code", "wrong-status", "wrong-location", "missing-profile"];

    private static readonly IReadOnlyList<ControllerActionDescriptor> _discoveredActionDescriptors = DiscoverControllerActionDescriptors();

    private static List<ControllerActionDescriptor> DiscoverControllerActionDescriptors()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMvcCore()
            .AddApplicationPart(typeof(HQSCare.Api.AssemblyMarker).Assembly);

        using var sp = services.BuildServiceProvider();
        var provider = sp.GetRequiredService<IActionDescriptorCollectionProvider>();

        return provider.ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .Where(cad => typeof(ApiControllerBase).IsAssignableFrom(cad.ControllerTypeInfo.AsType()))
            .ToList();
    }

    private static readonly Dictionary<string, ExpectedOperationSpec> _authoritativeExpectedErrorMatrix =
        CreateAuthoritativeExpectedErrorMatrix();

    private static Dictionary<string, ExpectedOperationSpec> CreateAuthoritativeExpectedErrorMatrix()
    {
        Dictionary<string, ExpectedOperationSpec>[] featureMappings =
        [
            CreateMasterDataOracle(),
            CreateAccountsAndAuthenticationOracle(),
            CreateCareTasksOracle(),
            CreateWorkerPortalOracle(),
            CreateFindingsAndInspectionsOracle(),
            CreateHarvestAndReportingOracle(),
            CreateCropSeasonsAndProtocolsOracle(),
            CreateOrchardLayoutOracle(),
            CreateInputCoordinationOracle(),
            CreateSupplyAndInventoryOracle(),
            CreateOutputContractsOracle(),
            CreateOfferResponsesOracle(),
            CreateShipmentAndSettlementOracle(),
        ];

        return featureMappings.SelectMany(mappings => mappings)
            .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);
    }

    [Test]
    public void ProductionRegistry_ShouldContainRegisterPlantsMapping_WithoutTestMutation()
    {
        var registry = OpenApiErrorMappingRegistry.Instance;
        var key = (typeof(PlantsController), nameof(PlantsController.RegisterPlantsAsync));
        Assert.That(registry.Mappings.ContainsKey(key), Is.True,
            "Plants_RegisterPlants must be mapped in production OpenApiErrorMappingRegistry.");
        Assert.That(registry.Mappings[key].ExpectedOperationId, Is.EqualTo("Plants_RegisterPlants"));
    }

    [Test]
    public void AllOperations_MustBeMapped()
    {
        var registry = OpenApiErrorMappingRegistry.Instance;

        Assert.That(_authoritativeExpectedErrorMatrix, Has.Count.EqualTo(ExpectedMergedOperationCount),
            "The oracle must cover all 302 reviewed operations.");
        Assert.That(registry.Mappings, Has.Count.EqualTo(_authoritativeExpectedErrorMatrix.Count),
            "Registry operation count must match the reviewed oracle.");

        foreach (var (opId, spec) in _authoritativeExpectedErrorMatrix)
        {
            var mapping = registry.FindMapping(spec.ControllerType, spec.ActionMethodName);
            Assert.That(mapping, Is.Not.Null, $"Mapping for operation '{opId}' must be registered.");
            Assert.That(mapping!.ExpectedOperationId, Is.EqualTo(spec.OperationId),
                $"OperationId mismatch for action '{spec.ActionMethodName}'.");
        }
    }

    [Test]
    public void ActionLinkage_AllControllerActions_MustMatchRegistryAndOracleBidirectionally()
    {
        var discoveredActions = _discoveredActionDescriptors;

        Assert.That(discoveredActions, Has.Count.EqualTo(_authoritativeExpectedErrorMatrix.Count),
            "Discovered API controller actions must match the reviewed oracle count.");

        var registry = OpenApiErrorMappingRegistry.Instance;

        // 1. Every discovered controller action descriptor must be registered with exact matching ExpectedOperationId
        foreach (var cad in discoveredActions)
        {
            var controllerType = cad.ControllerTypeInfo.AsType();
            var method = cad.MethodInfo;
            var computedOpId = $"{cad.ControllerName}_{cad.ActionName}";

            var mapping = registry.FindMapping(controllerType, method.Name);
            Assert.That(mapping, Is.Not.Null,
                $"Missing registry mapping for controller action '{controllerType.Name}.{method.Name}'.");
            Assert.That(mapping!.ExpectedOperationId, Is.EqualTo(computedOpId),
                $"OperationId mismatch for '{controllerType.Name}.{method.Name}'. Computed '{computedOpId}', registry has '{mapping.ExpectedOperationId}'.");
            Assert.That(mapping.ExpectedOperationId, Is.EqualTo($"{cad.ControllerName}_{cad.ActionName}"),
                $"ControllerActionDescriptor naming mismatch for '{controllerType.Name}.{method.Name}'.");
        }

        // 2. Bidirectional: no orphan mappings in registry without a discovered controller action descriptor
        foreach (var ((controllerType, actionMethodName), mapping) in registry.Mappings)
        {
            var match = discoveredActions.FirstOrDefault(cad =>
                cad.ControllerTypeInfo.AsType() == controllerType && cad.MethodInfo.Name == actionMethodName);
            Assert.That(match, Is.Not.Null,
                $"Orphan mapping in registry: '{controllerType.Name}.{actionMethodName}' has no matching MVC controller action descriptor.");
        }
    }

    [Test]
    public void EffectiveMapping_MustMatchAuthoritativeOracle()
    {
        VerifyRegistryAgainstOracle(OpenApiErrorMappingRegistry.Instance.Mappings, _authoritativeExpectedErrorMatrix);
    }

    [Test]
    public void AllRequestBodyOperations_MustHave415AndContentNegotiationProfile()
    {
        var registry = OpenApiErrorMappingRegistry.Instance;

        var bodyOps = _authoritativeExpectedErrorMatrix
            .Where(x => x.Value.HasRequestBody)
            .ToList();

        Assert.That(bodyOps, Has.Count.EqualTo(158 + 9 + 9 + 1),
            "All 177 operations with a structured request body must declare the content negotiation profile.");
        Assert.That(bodyOps.Where(entry => entry.Value.ControllerType == typeof(PhiEvidenceController)).Select(entry => entry.Key),
            Is.EquivalentTo(_expectedPhiEvidenceBodyOperations));

        foreach (var (opId, spec) in bodyOps)
        {
            var mapping = registry.FindMapping(spec.ControllerType, spec.ActionMethodName)!;
            Assert.That(mapping.AppliedProfiles, Does.Contain("common-content-negotiation"),
                $"Body operation '{opId}' must include 'common-content-negotiation' profile.");

            Assert.That(spec.StatusErrors.ContainsKey(415), Is.True,
                $"Body operation '{opId}' must declare status 415 in authoritative oracle.");
        }
    }

    internal static string? ResolveOpenApiJsonPath([CallerFilePath] string sourceFilePath = "")
    {
        var candidateRoots = new List<string?>
        {
            TestContext.CurrentContext.TestDirectory,
            Path.GetDirectoryName(sourceFilePath)
        };

        foreach (var startRoot in candidateRoots)
        {
            if (string.IsNullOrWhiteSpace(startRoot))
            {
                continue;
            }

            var dir = new DirectoryInfo(startRoot);
            while (dir is not null)
            {
                var candidate = Path.Combine(dir.FullName, "src", "Api", "openapi.json");
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                dir = dir.Parent;
            }
        }

        return null;
    }

    [Test]
    public void OpenApiDocument_ShouldContainUc049PathsAndSchemas()
    {
        var openApiPath = ResolveOpenApiJsonPath();

        Assert.That(openApiPath, Is.Not.Null, "Could not locate src/Api/openapi.json from TestDirectory or CallerFilePath.");

        var bytes = File.ReadAllBytes(openApiPath!);
        var hasUtf8Bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var hasCr = Array.IndexOf(bytes, (byte)'\r') >= 0;

        using var doc = JsonDocument.Parse(bytes);
        var root = doc.RootElement;
        var paths = root.GetProperty("paths");
        var operationCount = paths.EnumerateObject()
            .SelectMany(p => p.Value.EnumerateObject())
            .Count(op => op.Name is "get" or "post" or "put" or "patch" or "delete");

        var hasOverviewPath = paths.TryGetProperty("/api/crop-seasons/{id}/care-plan", out var overviewPath);
        var hasAdjustmentsPath = paths.TryGetProperty("/api/crop-seasons/{id}/care-plan/adjustments", out var adjustmentsPath);

        var hasStartPath = paths.TryGetProperty("/api/care-tasks/{id}/start", out var startPath);
        var hasCompletePath = paths.TryGetProperty("/api/care-tasks/{id}/complete", out var completePath);
        var hasReworkPath = paths.TryGetProperty("/api/care-tasks/{id}/rework", out var reworkPath);
        var hasVerifyPath = paths.TryGetProperty("/api/care-tasks/{id}/verify", out var verifyPath);
        var hasPhotosPath = paths.TryGetProperty("/api/care-tasks/{id}/photos", out var photosPath);
        var hasPhotoByIdPath = paths.TryGetProperty("/api/care-tasks/{id}/photos/{photoId}", out var photoByIdPath);

        var schemas = root.GetProperty("components").GetProperty("schemas");
        string[] expectedSchemas =
        [
            "AdjustCarePlanRequest",
            "AdjustCarePlanResponse",
            "SeasonalCarePlanDetailResponse",
            "SeasonalCarePlanActiveStageResponse",
            "SeasonalCarePlanExpectedCareItemResponse",
            "PagedAdjustmentsResponse",
            "CarePlanAdjustmentResponse",
            "StartCareTaskRequest",
            "CompleteCareTaskRequest",
            "RequestCareTaskReworkRequest",
            "VerifyCareTaskRequest",
            "ResourceVerificationItem",
            "CareTaskActionResponse",
            "AttachmentResponse"
        ];
        string[] legacyDateTypes = ["string", "null"];
        string[] expectedRequiredFields =
        [
            "careActionId",
            "adjustedRule",
            "reason",
            "rowVersion"
        ];

        Assert.Multiple(() =>
        {
            Assert.That(hasUtf8Bom, Is.False, "openapi.json must not contain a UTF-8 BOM.");
            Assert.That(hasCr, Is.False, "openapi.json must use LF line endings (no CR bytes).");
            Assert.That(operationCount, Is.EqualTo(ExpectedMergedOperationCount),
                "openapi.json must declare the same operations as the merged oracle.");

            Assert.That(hasOverviewPath, Is.True);
            Assert.That(overviewPath.TryGetProperty("get", out var getOverviewOp), Is.True);
            Assert.That(getOverviewOp.GetProperty("operationId").GetString(), Is.EqualTo("CropSeasons_GetSeasonalCarePlan"));

            Assert.That(hasAdjustmentsPath, Is.True);
            Assert.That(adjustmentsPath.TryGetProperty("post", out var postAdjustmentOp), Is.True);
            Assert.That(postAdjustmentOp.GetProperty("operationId").GetString(), Is.EqualTo("CropSeasons_AdjustCarePlan"));
            Assert.That(adjustmentsPath.TryGetProperty("get", out var getAdjustmentsOp), Is.True);
            Assert.That(getAdjustmentsOp.GetProperty("operationId").GetString(), Is.EqualTo("CropSeasons_GetCarePlanAdjustments"));

            Assert.That(hasStartPath, Is.True);
            Assert.That(startPath.TryGetProperty("post", out var postStartOp), Is.True);
            Assert.That(postStartOp.GetProperty("operationId").GetString(), Is.EqualTo("CareTasks_Start"));

            Assert.That(hasCompletePath, Is.True);
            Assert.That(completePath.TryGetProperty("post", out var postCompleteOp), Is.True);
            Assert.That(postCompleteOp.GetProperty("operationId").GetString(), Is.EqualTo("CareTasks_Complete"));

            Assert.That(hasReworkPath, Is.True);
            Assert.That(reworkPath.TryGetProperty("post", out var postReworkOp), Is.True);
            Assert.That(postReworkOp.GetProperty("operationId").GetString(), Is.EqualTo("CareTasks_Rework"));

            Assert.That(hasVerifyPath, Is.True);
            Assert.That(verifyPath.TryGetProperty("post", out var postVerifyOp), Is.True);
            Assert.That(postVerifyOp.GetProperty("operationId").GetString(), Is.EqualTo("CareTasks_Verify"));

            Assert.That(hasPhotosPath, Is.True);
            Assert.That(photosPath.TryGetProperty("post", out var postUploadPhotoOp), Is.True);
            Assert.That(postUploadPhotoOp.GetProperty("operationId").GetString(), Is.EqualTo("CareTasks_UploadPhoto"));
            Assert.That(postUploadPhotoOp.TryGetProperty("requestBody", out var uploadReqBody), Is.True);
            Assert.That(uploadReqBody.GetProperty("content").TryGetProperty("multipart/form-data", out _), Is.True);
            Assert.That(postUploadPhotoOp.TryGetProperty("parameters", out var uploadParams), Is.True);
            Assert.That(uploadParams.EnumerateArray().Any(p =>
                string.Equals(p.GetProperty("name").GetString(), "Idempotency-Key", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(p.GetProperty("in").GetString(), "header", StringComparison.OrdinalIgnoreCase)), Is.True);

            Assert.That(hasPhotoByIdPath, Is.True);
            Assert.That(photoByIdPath.TryGetProperty("get", out var getPhotoOp), Is.True);
            Assert.That(getPhotoOp.GetProperty("operationId").GetString(), Is.EqualTo("CareTasks_GetPhoto"));
            var getPhoto200Content = getPhotoOp.GetProperty("responses").GetProperty("200").GetProperty("content");
            Assert.That(getPhoto200Content.TryGetProperty("image/jpeg", out _), Is.True);
            Assert.That(getPhoto200Content.TryGetProperty("image/png", out _), Is.True);
            Assert.That(getPhoto200Content.TryGetProperty("image/webp", out _), Is.True);

            foreach (var schemaName in expectedSchemas)
            {
                Assert.That(schemas.TryGetProperty(schemaName, out _), Is.True,
                    $"openapi.json components.schemas must contain '{schemaName}'.");
            }

            var requestSchema = schemas.GetProperty("AdjustCarePlanRequest");
            var legacyDate = requestSchema.GetProperty("properties").GetProperty("effectiveDate");
            Assert.That(legacyDate.GetProperty("format").GetString(), Is.EqualTo("date"));
            Assert.That(legacyDate.GetProperty("type").EnumerateArray().Select(t => t.GetString()),
                Is.EquivalentTo(legacyDateTypes));
            var actualRequired = requestSchema.GetProperty("required")
                .EnumerateArray()
                .Select(e => e.GetString()!)
                .ToArray();
            Assert.That(actualRequired, Is.EquivalentTo(expectedRequiredFields));
        });
    }

    [Test]
    public void OpenApiDocument_ShouldContainOrchardLayoutEvolutionStep1PathsAndSchemas()
    {
        var openApiPath = ResolveOpenApiJsonPath();
        Assert.That(openApiPath, Is.Not.Null, "Could not locate src/Api/openapi.json from TestDirectory or CallerFilePath.");

        var bytes = File.ReadAllBytes(openApiPath!);
        using var doc = JsonDocument.Parse(bytes);
        var root = doc.RootElement;
        var paths = root.GetProperty("paths");
        var schemas = root.GetProperty("components").GetProperty("schemas");

        (string Path, string Method, string OperationId, string[] ProblemStatuses)[] expectedOps =
        [
            ("/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions/{positionId}", "delete", "PlantPositions_DeletePosition", ["400", "401", "403", "404", "409"]),
            ("/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions", "delete", "PlantPositions_ClearRowPositions", ["400", "401", "403", "404", "409"]),
            ("/api/orchards/{orchardId}/relocate", "post", "Orchards_RelocateOrchard", ["400", "401", "403", "404", "409", "415"]),
            ("/api/orchards/{orchardId}/zones/{zoneId}/rows/auto-generate/preview", "post", "PlantingRows_PreviewAutoGenerateLayout", ["400", "401", "403", "404", "409", "415"]),
            ("/api/orchards/{orchardId}/zones/{zoneId}/rows/auto-generate", "post", "PlantingRows_AutoGenerateLayout", ["400", "401", "403", "404", "409", "415"]),
            ("/api/orchards/{orchardId}/versions", "post", "Orchards_CreateLayoutVersion", ["400", "401", "403", "404", "409", "415"]),
            ("/api/orchards/{orchardId}/versions", "get", "Orchards_GetLayoutVersions", ["400", "401", "403", "404"]),
            ("/api/orchards/{orchardId}/versions/{versionId}", "get", "Orchards_GetLayoutVersionById", ["400", "401", "403", "404", "409"]),
            ("/api/orchards/{orchardId}/versions/{versionId}", "patch", "Orchards_UpdateLayoutVersion", ["400", "401", "403", "404", "409", "415"]),
            ("/api/orchards/{orchardId}/versions/{versionId}", "delete", "Orchards_DeleteLayoutVersion", ["400", "401", "403", "404", "409"]),
            ("/api/orchards/{orchardId}/zones/{zoneId}/rows/copy-from-version", "post", "PlantingRows_CopyLayoutFromVersion", ["400", "401", "403", "404", "409", "415"])
        ];

        string[] expectedSchemas =
        [
            "DeletePlantPositionResponse",
            "ClearRowPositionsResponse",
            "RelocateOrchardRequest",
            "RelocateOrchardResponse",
            "AutoGenerateZoneLayoutRequest",
            "AutoGenerateRowPreviewItemResponse",
            "AutoGenerateZoneLayoutPreviewResponse",
            "AutoGenerateCreatedRowResponse",
            "AutoGenerateZoneLayoutResponse",
            "CreateOrchardLayoutVersionRequest",
            "UpdateOrchardLayoutVersionRequest",
            "OrchardLayoutVersionSummaryResponse",
            "OrchardLayoutVersionDetailResponse",
            "VersionedZoneDetailResponse",
            "VersionedSeasonSummaryResponse",
            "VersionedRowDetailResponse",
            "VersionedPositionDetailResponse",
            "VersionedPlantSnapshotResponse",
            "CopyZoneLayoutFromVersionRequest",
            "PlantPositionHistoryResponse"
        ];

        Assert.Multiple(() =>
        {
            foreach (var (path, method, operationId, problemStatuses) in expectedOps)
            {
                Assert.That(paths.TryGetProperty(path, out var pathObj), Is.True, $"Missing path '{path}'.");
                Assert.That(pathObj.TryGetProperty(method, out var opObj), Is.True, $"Missing method '{method}' on '{path}'.");
                Assert.That(opObj.GetProperty("operationId").GetString(), Is.EqualTo(operationId));

                var responses = opObj.GetProperty("responses");
                foreach (var status in problemStatuses)
                {
                    Assert.That(responses.TryGetProperty(status, out var respObj), Is.True, $"Operation '{operationId}' missing status '{status}'.");
                    Assert.That(respObj.GetProperty("content").TryGetProperty(ProblemDetailsDefaults.ProblemJsonMediaType, out _), Is.True,
                        $"Operation '{operationId}' status '{status}' must use application/problem+json.");
                    Assert.That(respObj.TryGetProperty("x-error-codes", out var errCodes), Is.True,
                        $"Operation '{operationId}' status '{status}' must include x-error-codes.");
                    Assert.That(errCodes.GetArrayLength(), Is.GreaterThan(0),
                        $"Operation '{operationId}' status '{status}' x-error-codes must be non-empty.");
                }
            }

            foreach (var schemaName in expectedSchemas)
            {
                Assert.That(schemas.TryGetProperty(schemaName, out _), Is.True,
                    $"openapi.json components.schemas must contain '{schemaName}'.");
            }

            var autoGenSchema = schemas.GetProperty("AutoGenerateZoneLayoutRequest");
            var autoGenRequired = autoGenSchema.GetProperty("required")
                .EnumerateArray()
                .Select(e => e.GetString()!)
                .ToArray();
            Assert.That(autoGenRequired, Is.EquivalentTo(["directionMode", "rowSizingMode", "positionSizingMode"]));

            var marginProp = autoGenSchema.GetProperty("properties").GetProperty("boundaryMarginMeters");
            Assert.That(marginProp.TryGetProperty("default", out var marginDefault), Is.True,
                "AutoGenerateZoneLayoutRequest.boundaryMarginMeters must declare default 1.5.");
            Assert.That(marginDefault.GetDouble(), Is.EqualTo(1.5));

            var historyProps = schemas.GetProperty("PlantPositionHistoryResponse").GetProperty("properties");
            Assert.That(historyProps.TryGetProperty("isPositionDeleted", out _), Is.True,
                "PlantPositionHistoryResponse must expose isPositionDeleted.");
        });
    }

    [Test]
    public void TransformerOutput_MustSynthesize415AndInjectExtensions()
    {
        var cad = _discoveredActionDescriptors.First(d =>
            d.ControllerTypeInfo.AsType() == typeof(AuthController) && d.MethodInfo.Name == nameof(AuthController.LoginAsync));

        var operation = new OpenApiOperation
        {
            OperationId = "Auth_Login",
            RequestBody = new OpenApiRequestBody()
        };

        OpenApiErrorMappingOperationTransformer.ApplyMappingCore(operation, cad, document: null);

        // 1. Verify 415 response synthesis with ProblemDetails schema
        Assert.That(operation.Responses, Is.Not.Null, "Operation Responses must not be null.");
        Assert.That(operation.Responses!.ContainsKey("415"), Is.True, "Transformer must synthesize status 415 for request body operations.");
        var response415 = (OpenApiResponse)operation.Responses["415"];
        Assert.That(response415.Content, Is.Not.Null, "Response 415 Content must not be null.");
        Assert.That(response415.Content!.TryGetValue(ProblemDetailsDefaults.ProblemJsonMediaType, out var mediaType415), Is.True,
            "Response 415 must contain application/problem+json media type.");
        Assert.That(mediaType415!.Schema, Is.Not.Null);
        Assert.That(mediaType415.Schema, Is.InstanceOf<OpenApiSchemaReference>());
        Assert.That(((OpenApiSchemaReference)mediaType415.Schema).Reference.Id, Is.EqualTo("ProblemDetails"));

        // Verify 415 Markdown description matches transformer contract (default status description + Possible Error Codes + conditions)
        Assert.That(response415.Description, Does.StartWith("Unsupported Media Type. Request body content type not supported."));
        Assert.That(response415.Description, Does.Contain("**Possible Error Codes:**"));
        Assert.That(response415.Description, Does.Contain("- `Common.UnsupportedMediaType` (location: `errorCode`): Request Content-Type is not supported by the endpoint."));
        Assert.That(response415.Description, Does.Contain("Conditions: Request payload Content-Type is missing or not supported (e.g. non-JSON body sent to JSON endpoint)."));

        // Verify 415 extensions
        Assert.That(response415.Extensions, Is.Not.Null);
        Assert.That(response415.Extensions!.TryGetValue("x-error-codes", out var extCodes415), Is.True);
        Assert.That(response415.Extensions!.TryGetValue("x-applied-profiles", out var extProfiles415), Is.True);

        var codesNode415 = ((JsonNodeExtension)extCodes415!).Node;
        var serializedCodes415 = JsonSerializer.Deserialize<List<OperationErrorCodeItem>>(codesNode415!.ToJsonString(), _serializerOptions)!;
        Assert.That(serializedCodes415, Has.Count.EqualTo(1));
        Assert.That(serializedCodes415[0].Code, Is.EqualTo("Common.UnsupportedMediaType"));
        Assert.That(serializedCodes415[0].Location, Is.EqualTo("errorCode"));
        Assert.That(serializedCodes415[0].Source, Is.EqualTo("profile"));

        var profilesNode415 = ((JsonNodeExtension)extProfiles415!).Node;
        var serializedProfiles415 = JsonSerializer.Deserialize<List<string>>(profilesNode415!.ToJsonString(), _serializerOptions)!;
        Assert.That(serializedProfiles415, Is.EquivalentTo(_expectedContentNegotiationProfile));

        // 2. Verify 400 response has extensions and error codes
        Assert.That(operation.Responses!.ContainsKey("400"), Is.True);
        var response400 = (OpenApiResponse)operation.Responses["400"];
        Assert.That(response400.Content, Is.Not.Null, "Response 400 Content must not be null.");
        Assert.That(response400.Content!.TryGetValue(ProblemDetailsDefaults.ProblemJsonMediaType, out var mediaType400), Is.True);
        Assert.That(mediaType400!.Schema, Is.Not.Null);
        Assert.That(mediaType400.Schema, Is.InstanceOf<OpenApiSchemaReference>());
        Assert.That(((OpenApiSchemaReference)mediaType400.Schema).Reference.Id, Is.EqualTo("ProblemDetails"));

        Assert.That(response400.Description, Does.StartWith("Bad Request. Request validation or model binding failed."));
        Assert.That(response400.Description, Does.Contain("**Possible Error Codes:**"));

        // Verify deterministic LF newline formatting without carriage return
        Assert.That(response415.Description, Does.Not.Contain("\r"), "Response 415 Description must use deterministic LF line endings without carriage return.");
        Assert.That(response400.Description, Does.Not.Contain("\r"), "Response 400 Description must use deterministic LF line endings without carriage return.");
        Assert.That(response415.Description, Does.Contain("\n\n**Possible Error Codes:**\n"), "Response 415 Description must format sections with LF line endings.");
        Assert.That(response400.Description, Does.Contain("\n\n**Possible Error Codes:**\n"), "Response 400 Description must format sections with LF line endings.");

        Assert.That(response400.Extensions, Is.Not.Null);
        Assert.That(response400.Extensions!.ContainsKey("x-error-codes"), Is.True);
        Assert.That(response400.Extensions!.ContainsKey("x-applied-profiles"), Is.True);

        var codesNode400 = ((JsonNodeExtension)response400.Extensions!["x-error-codes"]!).Node;
        var serializedCodes400 = JsonSerializer.Deserialize<List<OperationErrorCodeItem>>(codesNode400!.ToJsonString(), _serializerOptions)!;
        Assert.That(serializedCodes400.Any(c => c.Code == UserValidationCodes.IdentifierRequired), Is.True);

        var profilesNode400 = ((JsonNodeExtension)response400.Extensions!["x-applied-profiles"]!).Node;
        var serializedProfiles400 = JsonSerializer.Deserialize<List<string>>(profilesNode400!.ToJsonString(), _serializerOptions)!;
        Assert.That(serializedProfiles400, Does.Contain("common-model-binding-body"));
        Assert.That(serializedProfiles400, Does.Contain("common-validation-behaviour"));
    }

    [Test]
    public void TransformerOutput_AllRenderedDescriptions_MustUseDeterministicLfNewline_AcrossPlatforms()
    {
        foreach (var (opId, spec) in _authoritativeExpectedErrorMatrix)
        {
            var cad = _discoveredActionDescriptors.First(d =>
                d.ControllerTypeInfo.AsType() == spec.ControllerType && d.MethodInfo.Name == spec.ActionMethodName);

            var operation = new OpenApiOperation
            {
                OperationId = spec.OperationId,
                RequestBody = spec.HasRequestBody ? new OpenApiRequestBody() : null
            };

            OpenApiErrorMappingOperationTransformer.ApplyMappingCore(operation, cad, document: null);

            Assert.That(operation.Responses, Is.Not.Null, $"Responses for operation '{opId}' must not be null.");
            foreach (var (statusCode, resp) in operation.Responses!)
            {
                if (resp is OpenApiResponse apiResponse && !string.IsNullOrEmpty(apiResponse.Description))
                {
                    Assert.Multiple(() =>
                    {
                        Assert.That(apiResponse.Description, Does.Not.Contain("\r"),
                            $"Operation '{opId}' status '{statusCode}' description must use strictly LF newline without carriage return.");

                        if (apiResponse.Description.Contains("**Possible Error Codes:**", StringComparison.Ordinal))
                        {
                            Assert.That(apiResponse.Description, Does.Contain("\n\n**Possible Error Codes:**\n"),
                                $"Operation '{opId}' status '{statusCode}' description must separate header with LF newlines.");
                        }
                    });
                }
            }
        }
    }

    [Test]
    public void TransformerOutput_WhenOperationIdNullOrEmpty_MustThrow()
    {
        var cad = _discoveredActionDescriptors.First(d =>
            d.ControllerTypeInfo.AsType() == typeof(AuthController) && d.MethodInfo.Name == nameof(AuthController.LoginAsync));

        var opNull = new OpenApiOperation { OperationId = null };
        Assert.That(() => OpenApiErrorMappingOperationTransformer.ApplyMappingCore(opNull, cad, document: null),
            Throws.InstanceOf<InvalidOperationException>(),
            "Transformer must throw when operation.OperationId is null.");

        var opEmpty = new OpenApiOperation { OperationId = string.Empty };
        Assert.That(() => OpenApiErrorMappingOperationTransformer.ApplyMappingCore(opEmpty, cad, document: null),
            Throws.InstanceOf<InvalidOperationException>(),
            "Transformer must throw when operation.OperationId is empty.");
    }

    [Test]
    public void TransformerOutput_WhenOperationIdMismatched_MustThrow()
    {
        var cad = _discoveredActionDescriptors.First(d =>
            d.ControllerTypeInfo.AsType() == typeof(AuthController) && d.MethodInfo.Name == nameof(AuthController.LoginAsync));

        var operation = new OpenApiOperation
        {
            OperationId = "Wrong_OperationId"
        };

        Assert.That(() => OpenApiErrorMappingOperationTransformer.ApplyMappingCore(operation, cad, document: null),
            Throws.InstanceOf<InvalidOperationException>(),
            "Transformer must throw when operation.OperationId does not match registry.");
    }

    [Test]
    public void TransformerOutput_WhenActionNameMismatched_MustThrow()
    {
        var realCad = _discoveredActionDescriptors.First(d =>
            d.ControllerTypeInfo.AsType() == typeof(AuthController) && d.MethodInfo.Name == nameof(AuthController.LoginAsync));

        var cad = new ControllerActionDescriptor
        {
            ControllerTypeInfo = realCad.ControllerTypeInfo,
            ControllerName = realCad.ControllerName,
            ActionName = "DifferentActionName",
            MethodInfo = realCad.MethodInfo
        };

        var operation = new OpenApiOperation { OperationId = "Auth_Login" };
        Assert.That(() => OpenApiErrorMappingOperationTransformer.ApplyMappingCore(operation, cad, document: null),
            Throws.InstanceOf<InvalidOperationException>(),
            "Transformer must throw when ControllerActionDescriptor.ActionName does not match registry.");
    }

    // Bidirectional Verification Gate (R1 & F3)
    internal static void VerifyRegistryAgainstOracle(
        IReadOnlyDictionary<(Type ControllerType, string ActionMethodName), OperationMappingDefinition> actualMappings,
        Dictionary<string, ExpectedOperationSpec> expectedMatrix)
    {
        var profiles = OpenApiCommonProfiles.GetProfiles();

        // 1. Check operation count and bidirectional existence
        Assert.That(actualMappings, Has.Count.EqualTo(expectedMatrix.Count),
            $"Operation count mismatch. Expected {expectedMatrix.Count}, got {actualMappings.Count}.");

        var actualOpIds = actualMappings.Values.Select(m => m.ExpectedOperationId).ToList();
        var expectedOpIds = expectedMatrix.Keys.ToList();
        Assert.That(actualOpIds, Is.EquivalentTo(expectedOpIds),
            "ExpectedOperationId set in registry does not match authoritative oracle.");

        foreach (var (opId, spec) in expectedMatrix)
        {
            Assert.That(actualMappings.TryGetValue((spec.ControllerType, spec.ActionMethodName), out var mapping), Is.True,
                $"Mapping for operation '{opId}' ({spec.ControllerType.Name}.{spec.ActionMethodName}) must be present.");

            Assert.That(mapping!.ExpectedOperationId, Is.EqualTo(spec.OperationId),
                $"OperationId mismatch for '{opId}'. Expected '{spec.OperationId}', got '{mapping.ExpectedOperationId}'.");

            // 2. Exact profile set equivalence (two-way: no missing, no extra)
            Assert.That(mapping.AppliedProfiles, Is.EquivalentTo(spec.Profiles),
                $"Profiles for operation '{opId}' mismatch.");

            // 3. Exact status codes equivalence (two-way: no missing, no extra)
            var actualStatuses = mapping.ExplicitErrors.Select(e => e.StatusCode)
                .Concat(mapping.AppliedProfiles
                    .Where(profiles.ContainsKey)
                    .Select(p => profiles[p].HttpStatus)
                    .Where(s => s.HasValue)
                    .Select(s => s!.Value))
                .Distinct()
                .ToList();

            var expectedStatuses = spec.StatusErrors.Keys.ToList();
            Assert.That(actualStatuses, Is.EquivalentTo(expectedStatuses),
                $"Status codes for operation '{opId}' mismatch.");

            // 4. Exact (Code, Location) pairs equivalence per status (two-way: no missing, no extra)
            foreach (var (statusCode, expectedErrors) in spec.StatusErrors)
            {
                var effectiveActual = ResolveEffectiveErrors(mapping, profiles, statusCode);
                Assert.That(effectiveActual, Is.EquivalentTo(expectedErrors),
                    $"Operation '{opId}' status {statusCode} (Code, Location) tuples mismatch in registry.");
            }

            // 5. Direct Transformer Output Verification (Two-way check on actual serialized extensions & responses)
            var cad = _discoveredActionDescriptors.FirstOrDefault(d =>
                d.ControllerTypeInfo.AsType() == spec.ControllerType && d.MethodInfo.Name == spec.ActionMethodName);
            Assert.That(cad, Is.Not.Null,
                $"Missing MVC controller action descriptor for operation '{opId}' ({spec.ControllerType.Name}.{spec.ActionMethodName}).");

            var operation = new OpenApiOperation
            {
                OperationId = spec.OperationId
            };
            if (spec.HasRequestBody)
            {
                operation.RequestBody = new OpenApiRequestBody();
            }

            OpenApiErrorMappingOperationTransformer.ApplyMappingCore(operation, cad, document: null, explicitMapping: mapping);

            // Verify transformer output status codes match expected statuses
            Assert.That(operation.Responses, Is.Not.Null,
                $"Transformer output missing Responses for operation '{opId}'.");
            var outputStatuses = operation.Responses!.Keys
                .Where(k => int.TryParse(k, out _))
                .Select(int.Parse)
                .ToList();

            Assert.That(outputStatuses, Is.EquivalentTo(expectedStatuses),
                $"Transformer output status codes for operation '{opId}' mismatch.");

            foreach (var (statusCode, expectedErrors) in spec.StatusErrors)
            {
                var statusKey = statusCode.ToString(CultureInfo.InvariantCulture);
                Assert.That(operation.Responses!.TryGetValue(statusKey, out var respBase), Is.True,
                    $"Transformer output missing response {statusCode} for operation '{opId}'.");

                var resp = (OpenApiResponse)respBase!;
                Assert.That(resp.Extensions, Is.Not.Null,
                    $"Transformer output response {statusCode} for operation '{opId}' missing extensions.");

                // Verify output x-error-codes tuples
                Assert.That(resp.Extensions!.TryGetValue("x-error-codes", out var extCodes), Is.True,
                    $"Transformer output response {statusCode} for operation '{opId}' missing x-error-codes.");
                var codesNode = ((JsonNodeExtension)extCodes!).Node;
                var outputCodeItems = JsonSerializer.Deserialize<List<OperationErrorCodeItem>>(codesNode!.ToJsonString(), _serializerOptions)!;
                var outputTuples = outputCodeItems.Select(c => (c.Code, c.Location)).ToList();
                Assert.That(outputTuples, Is.EquivalentTo(expectedErrors),
                    $"Transformer output x-error-codes tuples for operation '{opId}' status {statusCode} mismatch.");

                // Verify output x-applied-profiles
                Assert.That(resp.Extensions!.TryGetValue("x-applied-profiles", out var extProfiles), Is.True,
                    $"Transformer output response {statusCode} for operation '{opId}' missing x-applied-profiles.");
                var profilesNode = ((JsonNodeExtension)extProfiles!).Node;
                var outputProfiles = JsonSerializer.Deserialize<List<string>>(profilesNode!.ToJsonString(), _serializerOptions)!;
                var expectedProfilesForStatus = spec.Profiles
                    .Where(pName => profiles.TryGetValue(pName, out var p) && (p.HttpStatus == statusCode || p.Codes.Any(c => c.DefaultHttpStatus == statusCode)))
                    .Distinct()
                    .ToList();
                Assert.That(outputProfiles, Is.EquivalentTo(expectedProfilesForStatus),
                    $"Transformer output x-applied-profiles for operation '{opId}' status {statusCode} mismatch.");
            }
        }
    }

    // Negative Fixtures for Gate Sensitivity (plan lines 563-566) - all invoking the shared bidirectional gate
    [Test]
    public void GateSensitivity_WhenMappingMissingCode_MustFail()
    {
        var mutated = CloneRegistry(OpenApiErrorMappingRegistry.Instance);
        var loginDef = mutated[(typeof(AuthController), nameof(AuthController.LoginAsync))];
        var def = new OperationMappingDefinition(loginDef.ControllerType, loginDef.ActionMethodName, loginDef.ExpectedOperationId);
        foreach (var p in loginDef.AppliedProfiles)
        {
            def.ApplyProfile(p);
        }
        // Mutate: omit UserValidationCodes.IdentifierRequired ("User.Identifier.Required") from Auth_Login 400
        foreach (var err in loginDef.ExplicitErrors)
        {
            if (err.StatusCode == StatusCodes.Status400BadRequest && err.Code == UserValidationCodes.IdentifierRequired)
            {
                continue;
            }
            def.AddOperationError(err.StatusCode, err.Code, err.Location, err.Conditions);
        }
        mutated[(typeof(AuthController), nameof(AuthController.LoginAsync))] = def;

        Assert.That(() => VerifyRegistryAgainstOracle(mutated, _authoritativeExpectedErrorMatrix),
            Throws.InstanceOf<AssertionException>(),
            "Gate must fail when User.Identifier.Required is missing from Auth_Login status 400.");
    }

    [Test]
    public void GateSensitivity_WhenMappingCodeChangesCase_MustFail()
    {
        var mutated = CloneRegistry(OpenApiErrorMappingRegistry.Instance);
        var key = (typeof(AuthController), nameof(AuthController.LoginAsync));
        var original = mutated[key];
        var changed = new OperationMappingDefinition(original.ControllerType, original.ActionMethodName, original.ExpectedOperationId);

        foreach (var profile in original.AppliedProfiles)
        {
            changed.ApplyProfile(profile);
        }

        foreach (var error in original.ExplicitErrors)
        {
            var code = error.Code == UserValidationCodes.IdentifierRequired
                ? error.Code.ToUpperInvariant()
                : error.Code;
            changed.AddOperationError(error.StatusCode, code, error.Location, error.Conditions);
        }
        mutated[key] = changed;

        Assert.That(() => VerifyRegistryAgainstOracle(mutated, _authoritativeExpectedErrorMatrix),
            Throws.TypeOf<AssertionException>().With.Message.Contains("Auth_Login"));
    }

    [Test]
    public void GateSensitivity_WhenStatusCodeWrong_MustFail()
    {
        var mutated = CloneRegistry(OpenApiErrorMappingRegistry.Instance);
        var def = new OperationMappingDefinition(typeof(AccountController), nameof(AccountController.GetMyProfileAsync), "Account_GetMyProfile");
        def.ApplyProfile("common-auth-challenge");
        // Mutate: Corrupt status code: User.NotFound under 400 instead of 404 on Account_GetMyProfile (plan line 564)
        def.AddOperationError(StatusCodes.Status400BadRequest, UserErrors.NotFoundCode, ErrorPayloadLocation.ErrorCode, string.Empty);
        mutated[(typeof(AccountController), nameof(AccountController.GetMyProfileAsync))] = def;

        Assert.That(() => VerifyRegistryAgainstOracle(mutated, _authoritativeExpectedErrorMatrix),
            Throws.InstanceOf<AssertionException>(),
            "Gate must fail when an error code is mapped to the wrong status code.");
    }

    [Test]
    public void GateSensitivity_WhenLocationWrong_MustFail()
    {
        var mutated = CloneRegistry(OpenApiErrorMappingRegistry.Instance);
        var loginDef = mutated[(typeof(AuthController), nameof(AuthController.LoginAsync))];
        var def = new OperationMappingDefinition(loginDef.ControllerType, loginDef.ActionMethodName, loginDef.ExpectedOperationId);
        foreach (var p in loginDef.AppliedProfiles)
        {
            def.ApplyProfile(p);
        }
        // Mutate: change location of User.Password.Required from ValidationErrorItem to ErrorCode (plan line 565)
        foreach (var err in loginDef.ExplicitErrors)
        {
            if (err.StatusCode == StatusCodes.Status400BadRequest && err.Code == UserValidationCodes.PasswordRequired)
            {
                def.AddOperationError(err.StatusCode, err.Code, ErrorPayloadLocation.ErrorCode, err.Conditions);
            }
            else
            {
                def.AddOperationError(err.StatusCode, err.Code, err.Location, err.Conditions);
            }
        }
        mutated[(typeof(AuthController), nameof(AuthController.LoginAsync))] = def;

        Assert.That(() => VerifyRegistryAgainstOracle(mutated, _authoritativeExpectedErrorMatrix),
            Throws.InstanceOf<AssertionException>(),
            "Gate must fail when User.Password.Required has the wrong payload location.");
    }

    [Test]
    public void GateSensitivity_WhenProfileMissing_MustFail()
    {
        var mutated = CloneRegistry(OpenApiErrorMappingRegistry.Instance);
        var loginMapping = mutated[(typeof(AuthController), nameof(AuthController.LoginAsync))];
        var def = new OperationMappingDefinition(loginMapping.ControllerType, loginMapping.ActionMethodName, loginMapping.ExpectedOperationId);
        // Mutate: Omit common-content-negotiation profile from Auth_Login 415
        def.ApplyProfile("common-model-binding-body");
        def.ApplyProfile("common-validation-behaviour");
        def.ApplyProfile("common-rate-limiting");
        def.ApplyProfile("common-uow-concurrency");
        foreach (var err in loginMapping.ExplicitErrors)
        {
            def.AddOperationError(err.StatusCode, err.Code, err.Location, err.Conditions);
        }
        mutated[(typeof(AuthController), nameof(AuthController.LoginAsync))] = def;

        Assert.That(() => VerifyRegistryAgainstOracle(mutated, _authoritativeExpectedErrorMatrix),
            Throws.InstanceOf<AssertionException>(),
            "Gate must fail when common-content-negotiation profile is omitted from Auth_Login.");
    }

    [Test]
    public void GateSensitivity_WhenExtraProfileAdded_MustFail()
    {
        var mutated = CloneRegistry(OpenApiErrorMappingRegistry.Instance);
        var profileMapping = mutated[(typeof(AccountController), nameof(AccountController.GetMyProfileAsync))];
        profileMapping.ApplyProfile("common-rate-limiting"); // Extra unexpected profile!

        Assert.That(() => VerifyRegistryAgainstOracle(mutated, _authoritativeExpectedErrorMatrix),
            Throws.InstanceOf<AssertionException>(),
            "Gate must fail when an unexpected profile is added.");
    }

    private static IEnumerable<TestCaseData> MasterDataMutations => _authoritativeExpectedErrorMatrix.Values
        .Where(spec => spec.ControllerType == typeof(FruitTypesController)
            || spec.ControllerType == typeof(VarietiesController)
            || spec.ControllerType == typeof(UnitsController)
            || spec.ControllerType == typeof(MemberOrchardsController))
        .SelectMany(spec => _masterDataMutationKinds
            .Select(mutation => new TestCaseData(spec.OperationId, mutation)));

    [TestCaseSource(nameof(MasterDataMutations))]
    public void GateSensitivity_WhenMasterDataMappingChanged_MustFail(string operationId, string mutation)
    {
        var spec = _authoritativeExpectedErrorMatrix[operationId];
        var key = (spec.ControllerType, spec.ActionMethodName);
        var mutated = CloneRegistry(OpenApiErrorMappingRegistry.Instance);
        var original = mutated[key];
        var target = original.ExplicitErrors.First(error => error.StatusCode == StatusCodes.Status400BadRequest);
        var replacement = new OperationMappingDefinition(
            original.ControllerType, original.ActionMethodName, original.ExpectedOperationId);

        foreach (var profile in original.AppliedProfiles)
        {
            if (mutation != "missing-profile" || profile != "common-auth-challenge")
            {
                replacement.ApplyProfile(profile);
            }
        }

        foreach (var error in original.ExplicitErrors)
        {
            if (error == target && mutation == "missing-code")
            {
                continue;
            }

            var status = error == target && mutation == "wrong-status"
                ? StatusCodes.Status409Conflict
                : error.StatusCode;
            var location = error == target && mutation == "wrong-location"
                ? ErrorPayloadLocation.ErrorCode
                : error.Location;
            replacement.AddOperationError(status, error.Code, location, error.Conditions);
        }

        mutated[key] = replacement;
        Assert.That(() => VerifyRegistryAgainstOracle(mutated, _authoritativeExpectedErrorMatrix),
            Throws.InstanceOf<AssertionException>(),
            $"Gate must reject mutation '{mutation}' for operation '{operationId}'.");
    }

    private static List<(string Code, string Location)> ResolveEffectiveErrors(
        OperationMappingDefinition mapping,
        Dictionary<string, ErrorCatalogProfileEntry> profiles,
        int statusCode)
    {
        var candidateCodes = new Dictionary<(string Code, string Location), (string Code, string Location)>();

        foreach (var pName in mapping.AppliedProfiles)
        {
            if (profiles.TryGetValue(pName, out var p))
            {
                var profileMatchesStatus = p.HttpStatus == statusCode;
                foreach (var c in p.Codes)
                {
                    if (profileMatchesStatus || c.DefaultHttpStatus == statusCode)
                    {
                        candidateCodes[(c.Code, c.Location)] = (c.Code, c.Location);
                    }
                }
            }
        }

        foreach (var err in mapping.ExplicitErrors)
        {
            if (err.StatusCode == statusCode)
            {
                var loc = OpenApiErrorCatalogDiscovery.FormatLocation(err.Location);
                candidateCodes[(err.Code, loc)] = (err.Code, loc);
            }
        }

        return candidateCodes.Values
            .OrderBy(x => x.Code, StringComparer.Ordinal)
            .ThenBy(x => x.Location, StringComparer.Ordinal)
            .ToList();
    }

    private static Dictionary<(Type, string), OperationMappingDefinition> CloneRegistry(OpenApiErrorMappingRegistry registry)
    {
        var copy = new Dictionary<(Type, string), OperationMappingDefinition>();
        foreach (var (k, v) in registry.Mappings)
        {
            var clone = new OperationMappingDefinition(v.ControllerType, v.ActionMethodName, v.ExpectedOperationId);
            foreach (var p in v.AppliedProfiles)
            {
                clone.ApplyProfile(p);
            }
            foreach (var err in v.ExplicitErrors)
            {
                clone.AddOperationError(err.StatusCode, err.Code, err.Location, err.Conditions);
            }
            copy[k] = clone;
        }
        return copy;
    }

    internal sealed class ExpectedOperationSpec
    {
        public required Type ControllerType { get; init; }
        public required string ActionMethodName { get; init; }
        public required string OperationId { get; init; }
        public required bool HasRequestBody { get; init; }
        public required List<string> Profiles { get; init; }
        public required Dictionary<int, List<(string Code, string Location)>> StatusErrors { get; init; }
    }
}
