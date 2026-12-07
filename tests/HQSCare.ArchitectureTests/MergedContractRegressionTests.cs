using System.Text.Json;
using HQSCare.Api.OpenApi;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class MergedContractRegressionTests
{
    [Test]
    public void ErrorCatalog_PreservesTheExactFe01FollowupIdentitiesAlongsideMain()
    {
        string[] documentCodes =
        [
            "CoordinationDocument.NotFound", "CoordinationDocument.InvalidFile", "CoordinationDocument.StorageNotConfigured",
            "CoordinationDocument.TargetType.Required", "CoordinationDocument.TargetType.InvalidValue",
            "CoordinationDocument.TargetId.Required", "CoordinationDocument.Id.Required",
            "CoordinationDocument.FileName.InvalidFormat", "CoordinationDocument.Content.OutOfRange"
        ];
        string[] dateCodes =
        [
            "InputCampaign.RegistrationNotStarted", "InputCampaign.InvalidRegistrationPeriod",
            "InputCampaign.RegistrationStartDate.Required", "InputCampaign.RegistrationStartDate.OutOfRange"
        ];
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();
        Assert.Multiple(() =>
        {
            Assert.That(catalog.Keys.Where(x => x.StartsWith("CoordinationDocument.", StringComparison.Ordinal)), Is.EquivalentTo(documentCodes));
            foreach (var code in dateCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Approved campaign identity '{code}' must remain after merge.");
            }
        });
    }

    [Test]
    public void OpenApiArtifact_ParsesAndRetainsMainAndFe01Endpoints()
    {
        var artifact = OpenApiErrorMappingIntegrityTests.ResolveOpenApiJsonPath();
        Assert.That(artifact, Is.Not.Null, "The OpenAPI artifact must be available from the test output or source tree.");
        using var document = JsonDocument.Parse(File.ReadAllText(artifact!));
        var paths = document.RootElement.GetProperty("paths");
        string[] expectedPaths =
        [
            "/api/auth/login", "/api/output-contracts/{id}/allocations",
            "/api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades", "/api/crop-seasons/{cropSeasonId}/harvests",
            "/api/input-campaigns/{campaignId}/demand-summary/export",
            "/api/input-documents/{targetType}/{targetId}", "/api/input-documents/{targetType}/{targetId}/{id}"
        ];
        Assert.Multiple(() =>
        {
            foreach (var path in expectedPaths)
            {
                Assert.That(paths.TryGetProperty(path, out _), Is.True, $"Merged endpoint '{path}' must remain in the contract.");
            }
        });
    }
}
