using System.Text.RegularExpressions;
using HQSCare.Api.OpenApi;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class OpenApiErrorCatalogIntegrityTests
{
    private static readonly Regex TwoSegmentRegex = new(
        @"^[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*$",
        RegexOptions.Compiled);

    private static readonly Regex ThreeSegmentRegex = new(
        @"^[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*$",
        RegexOptions.Compiled);

    [Test]
    public void ErrorCatalog_ShouldHave_Exact51Codes()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        var domainCount = catalog.Values.Count(c => c.Layer == "Domain");
        var appCount = catalog.Values.Count(c => c.Layer == "Application");
        var apiCount = catalog.Values.Count(c => c.Layer == "Api");

        Assert.Multiple(() =>
        {
            Assert.That(catalog, Has.Count.EqualTo(51), "Error catalog must contain exactly 51 unique codes.");
            Assert.That(domainCount, Is.EqualTo(12), "Domain layer must declare exactly 12 error codes.");
            Assert.That(appCount, Is.EqualTo(29), "Application layer must declare exactly 29 validation codes.");
            Assert.That(apiCount, Is.EqualTo(10), "Api layer must declare exactly 10 error codes.");
        });
    }

    [Test]
    public void ErrorCatalog_AllCodes_MustHaveAuthoritativeMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        foreach (var (code, entry) in catalog)
        {
            Assert.Multiple(() =>
            {
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty, $"Code '{code}' must have non-empty Description.");
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty, $"Code '{code}' must have non-empty Conditions.");
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty, $"Code '{code}' must have non-empty Distinctions.");
                Assert.That(entry.DefaultHttpStatus, Is.InRange(400, 599), $"Code '{code}' must have valid HTTP status code.");
                Assert.That(entry.DefaultLocation, Is.AnyOf("errorCode", "validationErrorItem", "both"),
                    $"Code '{code}' location must be 'errorCode', 'validationErrorItem', or 'both'.");
            });
        }
    }

    [Test]
    public void ErrorCatalog_DomainFactoryMethods_MustMatchDeclaredConstants()
    {
        var notFoundSample = UserErrors.NotFound(Guid.NewGuid());
        var lockedSample = UserErrors.AccountLockedTemporarily(5);

        Assert.Multiple(() =>
        {
            Assert.That(notFoundSample.Code, Is.EqualTo(UserErrors.NotFoundCode),
                "UserErrors.NotFound factory code must match UserErrors.NotFoundCode constant.");
            Assert.That(lockedSample.Code, Is.EqualTo(UserErrors.AccountLockedTemporarilyCode),
                "UserErrors.AccountLockedTemporarily factory code must match UserErrors.AccountLockedTemporarilyCode constant.");
        });
    }

    [Test]
    public void ErrorCatalog_NamingConventions_MustFollowLayerRules()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        foreach (var (code, entry) in catalog)
        {
            if (entry.Layer == "Domain" || entry.Layer == "Api")
            {
                Assert.That(TwoSegmentRegex.IsMatch(code), Is.True,
                    $"{entry.Layer} code '{code}' must follow 2-segment format {{Aggregate}}.{{RuleName}}.");
            }
            else if (entry.Layer == "Application")
            {
                if (code == ValidationErrorCodes.UnknownRule || code == ValidationErrorCodes.ValidationFailed)
                {
                    Assert.That(TwoSegmentRegex.IsMatch(code), Is.True,
                        $"Framework validation code '{code}' follows 2-segment format.");
                }
                else
                {
                    Assert.That(ThreeSegmentRegex.IsMatch(code), Is.True,
                        $"Application validation code '{code}' must follow 3-segment format {{Aggregate}}.{{Field}}.{{Rule}}.");
                }
            }
        }
    }
}
