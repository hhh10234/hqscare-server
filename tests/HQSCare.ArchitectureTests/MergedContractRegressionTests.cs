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
        DirectoryInfo? root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "HQSCare.sln")))
        {
            root = root.Parent;
        }
        Assert.That(root, Is.Not.Null);
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(root!.FullName, "src", "Api", "openapi.json")));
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
