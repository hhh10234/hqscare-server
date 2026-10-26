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
    public void ErrorCatalog_ShouldHave_ExactCodes()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        var domainCount = catalog.Values.Count(c => c.Layer == "Domain");
        var appCount = catalog.Values.Count(c => c.Layer == "Application");
        var apiCount = catalog.Values.Count(c => c.Layer == "Api");

        Assert.Multiple(() =>
        {
            Assert.That(catalog, Has.Count.EqualTo(163), "Error catalog must contain exactly 163 unique codes.");
            Assert.That(domainCount, Is.EqualTo(112), "Domain layer must declare exactly 112 error codes.");
            Assert.That(appCount, Is.EqualTo(41), "Application layer must declare exactly 41 validation codes.");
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
        var inventoryNotFoundSample = InventoryItemErrors.NotFound(Guid.NewGuid());
        var expenseNotFoundSample = OperationalExpenseErrors.NotFound(Guid.NewGuid());
        var varietyLifecycleNotFoundSample = VarietyLifecycleErrors.NotFound(Guid.NewGuid());
        var cropSeasonNotFoundSample = CropSeasonErrors.NotFound(Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(notFoundSample.Code, Is.EqualTo(UserErrors.NotFoundCode),
                "UserErrors.NotFound factory code must match UserErrors.NotFoundCode constant.");
            Assert.That(lockedSample.Code, Is.EqualTo(UserErrors.AccountLockedTemporarilyCode),
                "UserErrors.AccountLockedTemporarily factory code must match UserErrors.AccountLockedTemporarilyCode constant.");
            Assert.That(inventoryNotFoundSample.Code, Is.EqualTo(InventoryItemErrors.NotFoundCode),
                "InventoryItemErrors.NotFound factory code must match InventoryItemErrors.NotFoundCode constant.");
            Assert.That(expenseNotFoundSample.Code, Is.EqualTo(OperationalExpenseErrors.NotFoundCode),
                "OperationalExpenseErrors.NotFound factory code must match OperationalExpenseErrors.NotFoundCode constant.");
            Assert.That(varietyLifecycleNotFoundSample.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode),
                "VarietyLifecycleErrors.NotFound factory code must match VarietyLifecycleErrors.NotFoundCode constant.");
            Assert.That(cropSeasonNotFoundSample.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode),
                "CropSeasonErrors.NotFound factory code must match CropSeasonErrors.NotFoundCode constant.");
        });
    }

    [Test]
    public void ErrorCatalog_Batch3InventoryAndExpenseCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] expectedBatch3Codes =
        [
            InventoryItemErrors.NotFoundCode,
            "InventoryItem.NegativePhysicalCount",
            "InventoryItem.AdjustmentReasonRequired",
            "InventoryItem.UnitCannotBeChanged",
            "InventoryItem.InsufficientSourcePool",
            "InventoryItem.InvalidToolQuantity",
            "InventoryItem.InvalidReceiptPrice",
            "InventoryItem.InvalidConversionFactor",
            "InventoryItem.ItemNameRequired",
            "InventoryItem.AlreadyRetired",
            "InventoryItem.InvalidItemType",
            "InventoryItem.InvalidTransition",
            "InventoryItem.InvalidToolPrice",
            OperationalExpenseErrors.NotFoundCode,
            "OperationalExpense.InvalidAmount",
            "OperationalExpense.CategoryRequired",
            "OperationalExpense.DeferredTargetNotSupported"
        ];

        Assert.Multiple(() =>
        {
            foreach (var code in expectedBatch3Codes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain Batch 3 code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Domain"));
                Assert.That(entry.DefaultHttpStatus, Is.AnyOf(400, 404, 409));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_Batch4VarietyLifecycleAndCropSeasonCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] expectedBatch4Codes =
        [
            VarietyLifecycleErrors.NotFoundCode,
            "VarietyLifecycle.StagesRequired",
            "VarietyLifecycle.SeasonalStagesRequired",
            "VarietyLifecycle.DuplicateStageOrder",
            "VarietyLifecycle.InvalidStageOrder",
            "VarietyLifecycle.InvalidVersion",
            "VarietyLifecycle.StageNameRequired",
            "VarietyLifecycle.CareTypeRequired",
            "VarietyLifecycle.InvalidRecurrenceRule",
            "VarietyLifecycle.InvalidDefaultQuantity",
            "VarietyLifecycle.CrossOrchardInventoryItem",
            CropSeasonErrors.NotFoundCode,
            "CropSeason.SeasonNameRequired",
            "CropSeason.InvalidDates",
            "CropSeason.InitialSeasonalStageMismatch",
            "CropSeason.ActiveSeasonAlreadyExists",
            "CropSeason.SeasonNotActive",
            "CropSeason.CarePlanAlreadyApplied",
            "CropSeason.ActiveStageAlreadyExists",
            "CropSeason.AdjustmentReasonRequired",
            "CropSeason.CareActionNotFound",
            "CropSeason.StageNotFound",
            "CropSeason.InvalidStageTransition",
            "CropSeason.UnfinishedTasksRemain",
            "CropSeason.KeepReviewRequiresReasonAndNextDate",
            "CropSeason.ObservationsRequired",
            "CropSeason.OneTimeExpectedDateRequired",
            "CropSeason.CrossOrchardExpense"
        ];

        Assert.Multiple(() =>
        {
            foreach (var code in expectedBatch4Codes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain Batch 4 code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Domain"));
                Assert.That(entry.DefaultHttpStatus, Is.AnyOf(400, 404, 409));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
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
