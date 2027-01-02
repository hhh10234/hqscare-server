using System.Text.RegularExpressions;
using HQSCare.Api.OpenApi;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using NUnit.Framework;
using HQSCare.Application.Features.CareSchedule.Validation;
using HQSCare.Application.Features.CropSeasons.Validation;
using HQSCare.Application.Features.DeliveryLots.Validation;
using HQSCare.Application.Features.Findings.Validation;
using HQSCare.Application.Features.HarvestGrades.Validation;
using HQSCare.Application.Features.HarvestRecords.Validation;
using HQSCare.Application.Features.InputProducts.Validation;
using HQSCare.Application.Features.Inspections.Validation;
using HQSCare.Application.Features.InventoryItems.Validation;
using HQSCare.Application.Features.MaterialConsumption.Validation;
using HQSCare.Application.Features.OperationalCostSummaries.Validation;
using HQSCare.Application.Features.OperationalExpenses.Validation;
using HQSCare.Application.Features.Orchards.Validation;
using HQSCare.Application.Features.ProtocolCompliance.Validation;
using HQSCare.Application.Features.SupplyRequests.Validation;
using HQSCare.Application.Features.VarietyLifecycles.Validation;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class OpenApiErrorCatalogIntegrityTests
{
    private static readonly Regex _twoSegmentRegex = new(
        @"^[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*$",
        RegexOptions.Compiled);

    private static readonly Regex _threeSegmentRegex = new(
        @"^[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*$",
        RegexOptions.Compiled);

    [Test]
    public void ErrorCatalog_ShouldHave_ExactCodes()
    {
        var fullCatalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();
        var catalog = fullCatalog.Values
            .Where(entry => !IsReviewedG6Code(entry.Code, entry.Layer))
            .Where(entry => !IsStagingCode(entry.Code, entry.Layer)).ToList();

        var domainCount = catalog.Count(c => c.Layer == "Domain");
        var appCount = catalog.Count(c => c.Layer == "Application");
        var apiCount = catalog.Count(c => c.Layer == "Api");

        (string Code, int Status, string Location)[] phiDomainCodes =
        [
            ("CarePlanAdjustment.PhiShorteningForbidden", 409, "errorCode"),
            ("CarePlanAdjustment.PhiEvidenceInsufficient", 409, "errorCode"),
            ("DeliveryLot.PhiViolation", 409, "errorCode"),
            ("DeliveryLot.PhiEvidenceInsufficient", 409, "errorCode"),
            ("PhiEvidence.InvalidContent", 400, "both"),
            ("PhiEvidence.SelfReviewForbidden", 403, "errorCode"),
            ("PhiEvidence.NotFound", 404, "errorCode"),
            ("PhiEvidence.ApplicationAlreadyRecorded", 409, "errorCode")
        ];
        (string Code, int Status, string Location)[] calendarDomainCodes =
        [
            ("CareTask.VerificationDateOutOfRange", 400, "errorCode"),
            ("CareTask.NextOccurrenceDateOutOfRange", 409, "errorCode"),
            ("CropSeason.CarePlanDateOutOfRange", 400, "errorCode"),
            ("CropSeason.CarePlanOccurrenceDateOutOfRange", 409, "errorCode")
        ];
        string[] protocolEligibilityCodes = ["CropSeason.ProtocolNotEffective", "VarietyLifecycle.ScopeConflict"];
        string[] phiApplicationCodes =
        [
            "PhiEvidence.Content.Invalid",
            "PhiEvidence.Id.Required",
            "PhiEvidence.RowVersion.Invalid",
            "PhiEvidence.Review.Invalid",
            "ProtocolCompliance.PeriodEnd.BeforeStart"
        ];

        Assert.Multiple(() =>
        {
            // Union of develop (1094 codes, including FE-02, FE-03 and FE-04), FE-06 (+29 codes), FE-01 follow-ups (+13 codes),
            // Issue #48 (+9 codes: 3 Domain name conflicts + 5 Application InvalidUnicode + Common.FruitType.Unsupported),
            // FE-05 inventory list sort (+2 Application codes: InventoryItem.SortBy.InvalidValue, Common.SortDirection.InvalidValue),
            // FE-05 structured purchase package (+4 Domain + 6 Application = +10),
            // FE-02 closure (+7: 5 Domain + 2 Application), supply request changes (+10: 8 Domain + 2 Application),
            // delivery lot changes (+6: 4 Domain + 2 Application), inspection correction (+1 Domain), allocation floor (+1 Domain), contract amendment (+3 Domain),
            // Orchard Layout Evolution Step 1 (+49 codes: 10 Domain + 39 Application validation codes),
            // Cooperative VietGAP Protocol Governance (+55 net codes: +14 Domain net [-1 CrossOrchardInventoryItem, +15 new] + 41 Application net [-1 DefaultInventoryItemIdInvalid, +42 new]),
            // VietGAP PHI #99 (+8 Domain codes, +4 evidence validation codes, +1 protocol compliance period validation code),
            // mandatory care scheduling #99 (+1 Domain duplicate-occurrence conflict),
            // pagination error code unification (-6 redundant pagination validation codes),
            // InputCoordination flat query pagination normalization (-4 redundant pagination validation codes),
            // four calendar boundary Domain codes from RF-26–31 and four catalog validation codes.
            // and output coordination: reconfirmation (+2 Domain), harvest-bound delivery (+4), receipt and disposition (+10),
            // registration close, offer responses and adjustments (+16 Domain, +2 Application), shipments, returns, member settlement,
            // delivery schedule and supply capacity (+27 Domain: 29 new, 2 buyer delivery codes removed; +5 Application: 7 new, 2 removed).
            // allocation and supplementary requests to orchards nobody can answer for (+1 Domain),
            // mass units and dates of a contract, its supply requests and lots (+2 Domain, +6 Application),
            // used request and lot codes named by their own error (+2 Domain),
            // Only the 4 reviewed G6 codes and 7 reviewed FE-02 staging codes are excluded from historical catalog counts.
            Assert.That(fullCatalog, Has.Count.EqualTo(1430), "Merged error catalog must contain 1430 unique codes.");
            Assert.That(catalog, Has.Count.EqualTo(1419), "Non-G6, non-staging error catalog must contain 1419 unique codes.");
            Assert.That(domainCount, Is.EqualTo(615), "Non-G6, non-staging Domain layer must declare 615 error codes.");
            Assert.That(appCount, Is.EqualTo(792), "Application layer must declare 792 validation codes.");
            Assert.That(catalog.Single(c => c.Code == "Common.FruitType.Unsupported").Layer, Is.EqualTo("Application"));
            Assert.That(apiCount, Is.EqualTo(12), "Non-staging Api layer must declare 12 error codes.");
            Assert.That(fullCatalog.Values.Where(entry => entry.Code.StartsWith("SeasonOperation.", StringComparison.Ordinal))
                .Select(entry => (entry.Code, entry.Layer, entry.DefaultHttpStatus, entry.DefaultLocation)),
                Is.EquivalentTo([
                    ("SeasonOperation.Conflict", "Domain", 409, "errorCode"),
                    ("SeasonOperation.Missing", "Domain", 404, "errorCode"),
                    ("SeasonOperation.Input.Invalid", "Application", 400, "validationErrorItem")
                ]));
            Assert.That(fullCatalog.Values.Where(entry => entry.Code.StartsWith("DeliveryHold.", StringComparison.Ordinal))
                .Select(entry => (entry.Code, entry.Layer, entry.DefaultHttpStatus, entry.DefaultLocation)),
                Is.EquivalentTo([
                    ("DeliveryHold.Active", "Domain", 409, "errorCode"),
                    ("DeliveryHold.Conflict", "Domain", 409, "errorCode"),
                    ("DeliveryHold.NotFound", "Domain", 404, "errorCode"),
                    ("DeliveryHold.Field.Required", "Application", 400, "validationErrorItem"),
                    ("DeliveryHold.Decision.Invalid", "Application", 400, "validationErrorItem")
                ]));
            var duplicateCareTask = fullCatalog[CareTaskErrors.ExpectedCareTaskAlreadyExists.Code];
            Assert.That((duplicateCareTask.Layer, duplicateCareTask.DefaultHttpStatus, duplicateCareTask.DefaultLocation),
                Is.EqualTo(("Domain", 409, "errorCode")));
            Assert.That(catalog.Where(entry => phiDomainCodes.Any(expected => expected.Code == entry.Code))
                .Select(entry => (entry.Code, entry.Layer, entry.DefaultHttpStatus, entry.DefaultLocation)),
                Is.EquivalentTo(phiDomainCodes.Select(expected => (expected.Code, "Domain", expected.Status, expected.Location))));
            Assert.That(catalog.Where(entry => calendarDomainCodes.Any(expected => expected.Code == entry.Code))
                .Select(entry => (entry.Code, entry.Layer, entry.DefaultHttpStatus, entry.DefaultLocation)),
                Is.EquivalentTo(calendarDomainCodes.Select(expected => (expected.Code, "Domain", expected.Status, expected.Location))));
            Assert.That(catalog.Where(entry => protocolEligibilityCodes.Contains(entry.Code))
                .Select(entry => (entry.Code, entry.Layer, entry.DefaultHttpStatus, entry.DefaultLocation)),
                Is.EquivalentTo(protocolEligibilityCodes.Select(code => (code, "Domain", 409, "errorCode"))));
            Assert.That(catalog.Where(entry => phiApplicationCodes.Contains(entry.Code))
                .Select(entry => (entry.Code, entry.Layer, entry.DefaultHttpStatus, entry.DefaultLocation)),
                Is.EquivalentTo(phiApplicationCodes.Select(code => (code, "Application", 400, "validationErrorItem"))));
        });
    }

    private static bool IsStagingCode(string code, string layer) =>
        layer == "Domain" && code is "Attachment.UploadNotFound" or "Attachment.InvalidUploadPurpose" or "Attachment.UploadExpired"
            or "Attachment.UploadConflict" or "Attachment.InvalidFileContent" or "Attachment.UnsupportedFileType"
        || layer == "Api" && code == "Storage.PayloadTooLarge";

    [Test]
    public void ErrorCatalog_Staging_MatchesApprovedIdentitiesAndMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();
        (string Code, string Layer, int Status)[] expected =
        [
            ("Attachment.UploadNotFound", "Domain", 404), ("Attachment.InvalidUploadPurpose", "Domain", 400),
            ("Attachment.UploadExpired", "Domain", 400), ("Attachment.UploadConflict", "Domain", 409),
            ("Attachment.InvalidFileContent", "Domain", 400), ("Attachment.UnsupportedFileType", "Domain", 400),
            ("Storage.PayloadTooLarge", "Api", 413)
        ];
        Assert.That(catalog.Values.Where(e => IsStagingCode(e.Code, e.Layer)).Select(e => e.Code),
            Is.EquivalentTo(expected.Select(e => e.Code)));
        foreach (var (code, layer, status) in expected)
        {
            var entry = catalog[code];
            Assert.Multiple(() =>
            {
                Assert.That(entry.Layer, Is.EqualTo(layer));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(status));
                Assert.That(entry.DefaultLocation, Is.EqualTo("errorCode"));
                Assert.That(entry.Description, Is.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Empty);
            });
        }
    }

    [Test]
    public void ErrorCatalog_DeliveryInformation_MatchesExactIdentitiesAndMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();
        string[] expected = ["DeliveryLot.DeliveryInformationRequired", "DeliveryLot.DeliveryInformationTooLong"];
        var actual = catalog.Values.Where(x => x.Code.StartsWith("DeliveryLot.DeliveryInformation", StringComparison.Ordinal));
        Assert.That(actual.Select(x => x.Code), Is.EquivalentTo(expected));
        foreach (var code in expected)
        {
            var entry = catalog[code];
            Assert.Multiple(() =>
            {
                Assert.That(entry.Layer, Is.EqualTo("Domain"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("errorCode"));
                Assert.That(entry.Description, Is.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Empty);
            });
        }
    }

    [Test]
    public void ErrorCatalog_SupplementaryResponseInformation_MatchesExactIdentitiesAndMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();
        string[] expectedCodes =
        [
            "SupplementaryRequest.NotFound", "SupplementaryRequest.ShortageConditionNotMet",
            "SupplementaryRequest.AdditionalQuantityMustBePositive", "SupplementaryRequest.ResponseInformationRequired",
            "SupplementaryRequest.ResponseInformationTooLong", "SupplementaryRequest.QuantityExceedsRemaining",
            "SupplementaryRequest.Field.Required", "SupplementaryRequest.Field.InvalidValue", "SupplementaryRequest.AlreadyClosed",
            "SupplementaryRequest.EditHasDeliveries", "SupplementaryRequest.DeliveryDeadline.ExceedsExpiry"
        ];
        Assert.That(catalog.Values.Where(entry => entry.Code.StartsWith("SupplementaryRequest.", StringComparison.Ordinal))
            .Select(entry => entry.Code), Is.EquivalentTo(expectedCodes));
        Error[] errors = [SupplementaryRequestErrors.ResponseInformationRequired, SupplementaryRequestErrors.ResponseInformationTooLong];
        foreach (var error in errors)
        {
            var entry = catalog[error.Code];
            Assert.Multiple(() =>
            {
                Assert.That(error.Type, Is.EqualTo(ErrorType.Validation));
                Assert.That(entry.Layer, Is.EqualTo("Domain"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("errorCode"));
                Assert.That(entry.Description, Is.EqualTo(error.Description));
                Assert.That(entry.Conditions, Is.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Empty);
            });
        }
    }

    [Test]
    public void ErrorCatalog_Fe02ClosureCodes_MatchApprovedTypesAndMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();
        (Error Error, ErrorType Type, int Status)[] expected =
        [
            (OutputContractErrors.ContractNotOpen, ErrorType.Conflict, 409),
            (OutputContractErrors.ContractHasDeliveryLots, ErrorType.Conflict, 409),
            (OutputContractErrors.DeliveryLotAwaitingInspection, ErrorType.Validation, 400),
            (SupplementaryRequestErrors.AlreadyClosed, ErrorType.Conflict, 409)
        ];
        foreach (var item in expected)
        {
            var entry = catalog[item.Error.Code];
            Assert.Multiple(() =>
            {
                Assert.That(item.Error.Type, Is.EqualTo(item.Type), item.Error.Code);
                Assert.That(entry.Layer, Is.EqualTo("Domain"), item.Error.Code);
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(item.Status), item.Error.Code);
                Assert.That(entry.DefaultLocation, Is.EqualTo("errorCode"), item.Error.Code);
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty, item.Error.Code);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty, item.Error.Code);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty, item.Error.Code);
            });
        }
    }

    [Test]
    public void ErrorCatalog_Fe02SupplyRequestChangeCodes_MatchApprovedTypesAndMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();
        (Error Error, ErrorType Type, int Status)[] expected =
        [
            (OrchardSupplyRequestErrors.AlreadyClosed, ErrorType.Conflict, 409),
            (OrchardSupplyRequestErrors.NoChanges, ErrorType.Validation, 400),
            (SupplyRequestItemErrors.ResponseDeadlineNotExtended, ErrorType.Validation, 400),
            (SupplyRequestItemErrors.ResponseDeadlineInPast, ErrorType.Validation, 400),
            (SupplyRequestItemErrors.HasActiveCommitments, ErrorType.Conflict, 409),
            (SupplyRequestItemErrors.MemberPurchasePriceInvalid, ErrorType.Validation, 400),
            (SupplyRequestItemErrors.MemberPurchasePriceRequired, ErrorType.Validation, 400),
            (OutputCommitmentErrors.SupplyRequestClosed, ErrorType.Validation, 400),
            (OutputCommitmentErrors.TermsChanged, ErrorType.Conflict, 409),
            (OutputCommitmentErrors.NoReconfirmationNeeded, ErrorType.Conflict, 409)
        ];
        foreach (var item in expected)
        {
            var entry = catalog[item.Error.Code];
            Assert.Multiple(() =>
            {
                Assert.That(item.Error.Type, Is.EqualTo(item.Type), item.Error.Code);
                Assert.That(entry.Layer, Is.EqualTo("Domain"), item.Error.Code);
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(item.Status), item.Error.Code);
                Assert.That(entry.DefaultLocation, Is.EqualTo("errorCode"), item.Error.Code);
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty, item.Error.Code);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty, item.Error.Code);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty, item.Error.Code);
            });
        }
        foreach (var code in (string[])[SupplyRequestValidationCodes.ReasonRequired, SupplyRequestValidationCodes.ReasonTooLong])
        {
            Assert.That(catalog[code].Layer, Is.EqualTo("Application"), code);
            Assert.That(catalog[code].DefaultLocation, Is.EqualTo("validationErrorItem"), code);
        }
    }

    [Test]
    public void ErrorCatalog_Fe02DeliveryLotChangeCodes_MatchApprovedTypesAndMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();
        (Error Error, ErrorType Type, int Status)[] expected =
        [
            (DeliveryLotErrors.NotEditable, ErrorType.Conflict, 409),
            (DeliveryLotErrors.CodeAlreadyExists, ErrorType.Conflict, 409),
            (OrchardSupplyRequestErrors.CodeAlreadyExists, ErrorType.Conflict, 409),
            (DeliveryLotErrors.NoChanges, ErrorType.Validation, 400),
            (DeliveryLotErrors.DeliveryTripReferenceTooLong, ErrorType.Validation, 400),
            (DeliveryLotErrors.AllocationExceededConfirmationRequired, ErrorType.Validation, 400),
            (DeliveryLotErrors.NotInspected, ErrorType.Conflict, 409),
            (ContractAllocationErrors.BelowDeliveredQuantity(Guid.Empty, Guid.Empty, 0m), ErrorType.Validation, 400),
            (ContractItemErrors.RequiredBelowAccepted(Guid.Empty, 0m), ErrorType.Validation, 400),
            (ContractItemErrors.InUse, ErrorType.Conflict, 409),
            (ContractItemErrors.ScheduleDeadlineInPast, ErrorType.Validation, 400),
            (SupplyRequestItemErrors.DeliveryDeadlineExceedsContract, ErrorType.Validation, 400),
            (OutputContractErrors.NoChanges, ErrorType.Validation, 400),
            (DeliveryLotErrors.TermsReconfirmationRequired, ErrorType.Conflict, 409),
            (DeliveryLotErrors.HarvestUnitMismatch, ErrorType.Validation, 400),
            (DeliveryLotErrors.ExceedsHarvestRemaining, ErrorType.Validation, 400),
            (HarvestRecordErrors.BelowDeliveredQuantity, ErrorType.Conflict, 409),
            (DeliveryLotErrors.NotDelivered, ErrorType.Conflict, 409),
            (DeliveryLotErrors.NotReceived, ErrorType.Conflict, 409),
            (DeliveryLotErrors.ReceivedQuantityInvalid, ErrorType.Validation, 400),
            (DeliveryLotErrors.WeighingNoteRequired, ErrorType.Validation, 400),
            (DeliveryLotErrors.ReceiptDisputeReasonRequired, ErrorType.Validation, 400),
            (DeliveryLotErrors.ReceiptTextTooLong, ErrorType.Validation, 400),
            (DeliveryLotErrors.RejectionDispositionRequired, ErrorType.Validation, 400),
            (DeliveryLotErrors.DestructionReasonRequired, ErrorType.Validation, 400),
            (DeliveryLotErrors.DowngradedPriceMissing, ErrorType.Validation, 400),
            (SupplyRequestItemErrors.DowngradedPriceInvalid, ErrorType.Validation, 400),
            (OfferResponseErrors.RegistrationOpen, ErrorType.Validation, 400),
            (OfferResponseErrors.RegistrationAlreadyClosed, ErrorType.Conflict, 409),
            (OfferResponseErrors.OrchardNotAvailable, ErrorType.Conflict, 409),
            (OfferResponseErrors.NotPending, ErrorType.Conflict, 409),
            (OfferResponseErrors.ResponsePeriodEnded, ErrorType.Validation, 400),
            (OfferResponseErrors.DeclineReasonRequired, ErrorType.Validation, 400),
            (OfferResponseErrors.AllocationNotAccepted, ErrorType.Conflict, 409),
            (OfferResponseErrors.SupplementaryNotAccepted, ErrorType.Conflict, 409),
            (OfferResponseErrors.CommitmentRegistrationClosed, ErrorType.Conflict, 409),
            (OfferResponseErrors.CommitmentAllocationAccepted, ErrorType.Conflict, 409),
            (CommitmentAdjustmentErrors.NoAcceptedAllocation, ErrorType.Conflict, 409),
            (CommitmentAdjustmentErrors.InvalidQuantity, ErrorType.Validation, 400),
            (CommitmentAdjustmentErrors.BelowDelivered, ErrorType.Validation, 400),
            (CommitmentAdjustmentErrors.PendingExists, ErrorType.Conflict, 409),
            (CommitmentAdjustmentErrors.NotPending, ErrorType.Conflict, 409),
            (CommitmentAdjustmentErrors.TextRequired, ErrorType.Validation, 400),
            (BuyerShipmentErrors.CodeAlreadyExists, ErrorType.Conflict, 409),
            (BuyerShipmentErrors.LinesInvalid, ErrorType.Validation, 400),
            (BuyerShipmentErrors.AboveTolerance, ErrorType.Conflict, 409),
            (BuyerShipmentErrors.DateInvalid, ErrorType.Validation, 400),
            (BuyerShipmentErrors.ReturnExceedsShipped, ErrorType.Validation, 400),
            (BuyerShipmentErrors.ReturnPeriodEnded, ErrorType.Validation, 400),
            (SettlementStatementErrors.ContractNotEnded, ErrorType.Conflict, 409),
            (SettlementStatementErrors.LotsPending, ErrorType.Conflict, 409),
            (SettlementStatementErrors.ShipmentsMissing, ErrorType.Conflict, 409),
            (SettlementStatementErrors.PriceMissing, ErrorType.Conflict, 409),
            (SettlementStatementErrors.NothingToSettle, ErrorType.Validation, 400),
            (SettlementStatementErrors.InvalidStatus, ErrorType.Conflict, 409),
            (SettlementStatementErrors.DraftOutdated, ErrorType.Conflict, 409),
            (SettlementStatementErrors.DeductionInvalid, ErrorType.Validation, 400),
            (SettlementStatementErrors.InputAlreadyDeducted, ErrorType.Conflict, 409),
            (SettlementStatementErrors.ReasonRequired, ErrorType.Validation, 400),
            (SettlementStatementErrors.NotConfirmed, ErrorType.Conflict, 409),
            (SettlementStatementErrors.PaymentInvalid, ErrorType.Validation, 400),
            (SettlementStatementErrors.ReturnNotSettled, ErrorType.Conflict, 409),
            (ContractItemErrors.ScheduleQuantityMismatch, ErrorType.Validation, 400),
            (ContractItemErrors.ScheduleDeadlineInvalid, ErrorType.Validation, 400),
            (ContractItemErrors.TrancheLocked, ErrorType.Conflict, 409),
            (DeliveryLotErrors.AcceptedBelowShipped, ErrorType.Conflict, 409),
            (OutputCommitmentErrors.AboveExpectedYield, ErrorType.Conflict, 409),
            (SupplyRequestItemErrors.ServiceFeeInvalid, ErrorType.Validation, 400),
            (CropSeasonErrors.ExpectedYieldInvalid, ErrorType.Validation, 400)
        ];
        foreach (var item in expected)
        {
            var entry = catalog[item.Error.Code];
            Assert.Multiple(() =>
            {
                Assert.That(item.Error.Type, Is.EqualTo(item.Type), item.Error.Code);
                Assert.That(entry.Layer, Is.EqualTo("Domain"), item.Error.Code);
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(item.Status), item.Error.Code);
                Assert.That(entry.DefaultLocation, Is.EqualTo("errorCode"), item.Error.Code);
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty, item.Error.Code);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty, item.Error.Code);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty, item.Error.Code);
            });
        }
        foreach (var code in (string[])[DeliveryLotValidationCodes.ReasonRequired, DeliveryLotValidationCodes.ReasonTooLong])
        {
            Assert.That(catalog[code].Layer, Is.EqualTo("Application"), code);
            Assert.That(catalog[code].DefaultLocation, Is.EqualTo("validationErrorItem"), code);
        }
    }

    [Test]
    public void ErrorCatalog_Fe02CompletionCodes_MatchApprovedIdentitiesAndMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();
        (string Code, Error Error)[] expected =
        [
            ("OutputContract.FinalHandoverDocumentRequired", OutputContractErrors.FinalHandoverDocumentRequired)
        ];
        string[] expectedContractCodes =
        [
            "OutputContract.CodeAlreadyExists", "OutputContract.NotFound", "OutputContract.ExpiryDatePrecedesSigning",
            "OutputContract.ContractAlreadyCompleted", "OutputContract.ContractCompletionConditionsNotMet",
            "OutputContract.FinalHandoverDocumentRequired",
            "OutputContract.ContractNotOpen", "OutputContract.DeliveryLotAwaitingInspection", "OutputContract.ContractHasDeliveryLots",
            "OutputContract.NoChanges"
        ];
        var actualContractCodes = catalog.Values
            .Where(entry => entry.Layer == "Domain" && entry.Code.StartsWith("OutputContract.", StringComparison.Ordinal))
            .Select(entry => entry.Code);
        Assert.That(actualContractCodes, Is.EquivalentTo(expectedContractCodes));
        foreach (var item in expected)
        {
            var entry = catalog[item.Code];
            Assert.Multiple(() =>
            {
                Assert.That(item.Error.Code, Is.EqualTo(item.Code));
                Assert.That(item.Error.Type, Is.EqualTo(ErrorType.Validation));
                Assert.That(entry.Layer, Is.EqualTo("Domain"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("errorCode"));
                Assert.That(entry.Description, Is.EqualTo(item.Error.Description).And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            });
        }
    }

    [Test]
    public void ErrorCatalog_FulfillmentValidation_MatchesExactApprovedCodes()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();
        string[] codes = ["OutputContract.Id.Required", "ContractItem.Id.Required", "Attachment.Id.Required"];
        var actualCodes = typeof(FulfillmentValidationCodes).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(field => field.IsLiteral).Select(field => field.GetRawConstantValue() as string);
        Assert.That(actualCodes, Is.EquivalentTo(codes));
        foreach (var code in codes)
        {
            var entry = catalog[code];
            Assert.Multiple(() =>
            {
                Assert.That(entry.Layer, Is.EqualTo("Application"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("validationErrorItem"));
                Assert.That(entry.Description, Is.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Empty);
            });
        }
    }

    private static bool IsReviewedG6Code(string code, string layer)
        => layer == "Domain" && code is "SecurityOperation.BindingConflict" or "SecurityOperation.Pending"
            or "SecurityOperation.CredentialAlreadyIssued" or "SecurityOperation.NotAuthorized";

    [Test]
    public void ErrorCatalog_G6Codes_MustMatchExactReviewedIdentitiesAndMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        (string Code, Error Error, ErrorType Type, int Status)[] expected =
        [
            ("SecurityOperation.BindingConflict", SecurityOperationErrors.BindingConflict, ErrorType.Conflict, 409),
            ("SecurityOperation.Pending", SecurityOperationErrors.Pending, ErrorType.Conflict, 409),
            ("SecurityOperation.CredentialAlreadyIssued", SecurityOperationErrors.CredentialAlreadyIssued, ErrorType.Conflict, 409),
            ("SecurityOperation.NotAuthorized", SecurityOperationErrors.NotAuthorized, ErrorType.Forbidden, 403)
        ];
        var actual = catalog.Values.Where(entry => entry.Code.StartsWith("SecurityOperation.", StringComparison.Ordinal)).ToList();
        Assert.That(actual.Select(entry => entry.Code), Is.EquivalentTo(expected.Select(entry => entry.Code)));
        foreach (var item in expected)
        {
            var entry = catalog[item.Code];
            Assert.Multiple(() =>
            {
                Assert.That(item.Error.Code, Is.EqualTo(item.Code));
                Assert.That(item.Error.Type, Is.EqualTo(item.Type));
                Assert.That(entry.Layer, Is.EqualTo("Domain"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(item.Status));
                Assert.That(entry.DefaultLocation, Is.EqualTo("errorCode"));
                Assert.That(entry.Description, Is.EqualTo(item.Error.Description).And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            });
        }
    }

    [TestCase("SecurityOperation.BindingConflict", "Domain", true)]
    [TestCase("SecurityOperation.Pending", "Domain", true)]
    [TestCase("SecurityOperation.CredentialAlreadyIssued", "Domain", true)]
    [TestCase("SecurityOperation.NotAuthorized", "Domain", true)]
    [TestCase("SecurityOperation.Unreviewed", "Domain", false)]
    [TestCase("SecurityOperation.Pending", "Application", false)]
    [TestCase("SecurityOperation.Pending", "Api", false)]
    [TestCase("User.AccountInactive", "Domain", false)]
    public void HistoricalCatalogPartition_OnlyExcludesExactReviewedDomainCodes(string code, string layer, bool excluded)
        => Assert.That(IsReviewedG6Code(code, layer), Is.EqualTo(excluded));

    [Test]
    public void ErrorCatalog_MasterDataAndOrchardCodes_MustMatchReviewedBaseline()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();
        Dictionary<(string Layer, string Aggregate), string[]> expectedGroups = new()
        {
            [("Domain", "Orchard")] =
            [
                "Orchard.BoundaryModificationForbidden"
            ],
            [("Domain", "FruitType")] =
            [
                "FruitType.CodeAlreadyExists",
                "FruitType.NameAlreadyExists",
                "FruitType.NotFound",
                "FruitType.AlreadyInactive",
                "FruitType.AlreadyActive"
            ],
            [("Domain", "Variety")] =
            [
                "Variety.CodeAlreadyExists",
                "Variety.NameAlreadyExists",
                "Variety.NotFound",
                "Variety.AlreadyInactive",
                "Variety.AlreadyActive",
                "Variety.Inactive"
            ],
            [("Domain", "Unit")] =
            [
                "Unit.CodeAlreadyExists",
                "Unit.NameAlreadyExists",
                "Unit.NotFound",
                "Unit.AlreadyInactive",
                "Unit.AlreadyActive"
            ],
            [("Domain", "MemberOrchard")] =
            [
                "MemberOrchard.OwnerInactive",
                "MemberOrchard.OwnerAlreadyAssigned",
                "MemberOrchard.CodeAlreadyExists",
                "MemberOrchard.NameAlreadyExists",
                "MemberOrchard.NotFound",
                "MemberOrchard.AlreadyHasOwner",
                "MemberOrchard.InvalidBoundaryGeometry",
                "MemberOrchard.InvalidBoundarySrid",
                "MemberOrchard.AlreadyInactive",
                "MemberOrchard.AlreadyActive",
                "MemberOrchard.ReasonRequired",
                "MemberOrchard.InvalidOwnerId",
                "MemberOrchard.ZonesOutsideCorrectedBoundary",
                "MemberOrchard.BoundaryRequiresActiveOrchard",
                "MemberOrchard.OrchardInactive",
                "MemberOrchard.NotFoundForOwner",
                "MemberOrchard.NotAvailableForSupply",
                "MemberOrchard.BoundaryRequiredForRelocation"
            ],
            [("Application", "FruitType")] =
            [
                "FruitType.IsActive.Required",
                "FruitType.Code.Required",
                "FruitType.Code.TooLong",
                "FruitType.Name.Required",
                "FruitType.Name.TooLong",
                "FruitType.Name.InvalidUnicode",
                "FruitType.Description.TooLong",
                "FruitType.Id.Required",
                "FruitType.RowVersion.Required",
                "FruitType.RowVersion.InvalidFormat",
                "FruitType.Status.InvalidValue"
            ],
            [("Application", "Variety")] =
            [
                "Variety.FruitTypeId.Required",
                "Variety.IsActive.Required",
                "Variety.Code.Required",
                "Variety.Code.TooLong",
                "Variety.Name.Required",
                "Variety.Name.TooLong",
                "Variety.Name.InvalidUnicode",
                "Variety.Description.TooLong",
                "Variety.Id.Required",
                "Variety.RowVersion.Required",
                "Variety.RowVersion.InvalidFormat",
                "Variety.Status.InvalidValue"
            ],
            [("Application", "Unit")] =
            [
                "Unit.InputProductLinks.NullItem",
                "Unit.InputProductLinks.Duplicate",
                "Unit.InputProductId.Required",
                "Unit.IsStockUnit.Required",
                "Unit.IsPurchaseUnit.Required",
                "Unit.IsDefaultPurchase.Required",
                "Unit.InputProductId.Invalid",
                "Unit.IsActive.Required",
                "Unit.Code.Required",
                "Unit.Code.TooLong",
                "Unit.Name.Required",
                "Unit.Name.TooLong",
                "Unit.Description.TooLong",
                "Unit.Id.Required",
                "Unit.RowVersion.Required",
                "Unit.RowVersion.InvalidFormat",
                "Unit.Status.InvalidValue"
            ],
            [("Application", "MemberOrchard")] =
            [
                "MemberOrchard.TargetOwnerId.Required",
                "MemberOrchard.Status.InvalidValue",
                "MemberOrchard.Reason.Required",
                "MemberOrchard.OrchardId.Required",
                "MemberOrchard.Reason.TooLong",
                "MemberOrchard.Boundary.Required",
                "MemberOrchard.Id.Required",
                "MemberOrchard.Boundary.InvalidFormat",
                "MemberOrchard.RowVersion.Required",
                "MemberOrchard.RowVersion.InvalidFormat",
                "MemberOrchard.IsActive.Required",
                "MemberOrchard.OrchardCode.Required",
                "MemberOrchard.OrchardCode.TooLong",
                "MemberOrchard.OrchardName.Required",
                "MemberOrchard.OrchardName.TooLong",
                "MemberOrchard.OrchardName.InvalidUnicode",
                "MemberOrchard.Address.Required",
                "MemberOrchard.Address.TooLong",
                "MemberOrchard.ApproximateArea.OutOfRange",
                "MemberOrchard.ContactInformation.TooLong"
            ]
        };

        Assert.Multiple(() =>
        {
            foreach (var ((layer, aggregate), expectedCodes) in expectedGroups)
            {
                var actualCodes = catalog.Values
                    .Where(entry => entry.Layer == layer
                        && entry.Code.StartsWith(aggregate + ".", StringComparison.Ordinal))
                    .Select(entry => entry.Code);
                Assert.That(actualCodes, Is.EquivalentTo(expectedCodes),
                    $"The {layer} {aggregate} catalog must match the reviewed code set.");
            }
        });
    }

    [Test]
    public void ErrorCatalog_UserCodes_MustMatchReviewedAccountScope()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();
        string[] domainCodes =
        [
            "User.AccountInactive", "User.AccountLocked", "User.AccountLockedTemporarily",
            "User.AccountNotLocked", "User.CannotDeactivateSelf", "User.CannotDeleteSelf",
            "User.CannotModifyNonOrchardOwner", "User.EmailAlreadyExists", "User.EmailAlreadyVerified", "User.EmailVerificationCooldown", "User.EmailUnchanged",
            "User.ContactEmailNotVerified", "User.AccessResetDeliveryFailed", "User.InvalidAccessResetToken",
            "User.InvalidEmailVerificationCode", "User.InvalidCredentials",
            "User.InvalidCurrentPassword", "User.NotFound", "User.PhoneNumberAlreadyExists",
            "User.StatusAlreadySet", "User.UsernameAlreadyExists",
            "User.InvalidEmailChangeCode", "User.EmailChangeCooldown"
        ];
        string[] validationCodes =
        [
            "User.CurrentPassword.Required", "User.Email.InvalidFormat", "User.Email.Required",
            "User.Email.TooLong", "User.FullName.Required", "User.FullName.TooLong", "User.Id.Required",
            "User.Identifier.InvalidFormat", "User.Identifier.Required", "User.Identifier.TooLong",
            "User.Identifier.TooShort", "User.IdentityVerified.Required", "User.IsActive.Required", "User.NewPassword.MissingDigit",
            "User.NewPassword.MissingLowercase", "User.NewPassword.MissingSpecialChar",
            "User.NewPassword.MissingUppercase", "User.NewPassword.Required", "User.NewPassword.SameAsCurrent",
            "User.NewPassword.TooShort", "User.OrchardId.Required", "User.Password.MissingDigit",
            "User.Password.MissingLowercase", "User.Password.MissingSpecialChar", "User.Password.MissingUppercase",
            "User.Password.Required", "User.Password.TooShort", "User.PhoneNumber.InvalidFormat",
            "User.PhoneNumber.Required", "User.PhoneNumber.TooLong", "User.Reason.Required",
            "User.Reason.TooLong", "User.RowVersion.Required", "User.Username.InvalidFormat",
            "User.Username.Required", "User.Username.TooLong", "User.Username.TooShort",
            "User.Code.Required", "User.Code.InvalidFormat"
        ];

        Assert.Multiple(() =>
        {
            Assert.That(catalog.Values.Where(c => c.Layer == "Domain" && c.Code.StartsWith("User.", StringComparison.Ordinal))
                .Select(c => c.Code), Is.EquivalentTo(domainCodes));
            Assert.That(catalog.Values.Where(c => c.Layer == "Application" && c.Code.StartsWith("User.", StringComparison.Ordinal))
                .Select(c => c.Code), Is.EquivalentTo(validationCodes));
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
        var careTaskNotFoundSample = CareTaskErrors.NotFound(Guid.NewGuid());
        var workerNotFoundSample = WorkerErrors.NotFound(Guid.NewGuid());
        var inspectionNotFoundSample = InspectionResultErrors.NotFound(Guid.NewGuid());
        var findingNotFoundSample = FindingErrors.NotFound(Guid.NewGuid());
        var harvestGradeNotFoundSample = HarvestGradeErrors.NotFound(Guid.NewGuid());
        var harvestRecordNotFoundSample = HarvestRecordErrors.NotFound(Guid.NewGuid());
        var revenueTransactionNotFoundSample = RevenueTransactionErrors.NotFound(Guid.NewGuid());
        var seasonSummaryNotFoundSample = SeasonProductionSummaryErrors.NotFound(Guid.NewGuid());
        var orchardNotFoundSample = MemberOrchardErrors.NotFound(Guid.NewGuid());
        var zoneNotFoundSample = ZoneErrors.NotFound(Guid.NewGuid());
        var plantingRowNotFoundSample = PlantingRowErrors.NotFound(Guid.NewGuid());
        var plantPositionNotFoundSample = PlantPositionErrors.NotFound(Guid.NewGuid());
        var layoutVersionNotFoundSample = OrchardLayoutVersionErrors.NotFound(Guid.NewGuid());
        var sourceZoneNotFoundSample = OrchardLayoutVersionErrors.SourceZoneNotFoundInVersion(Guid.NewGuid());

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
            Assert.That(careTaskNotFoundSample.Code, Is.EqualTo(CareTaskErrors.NotFoundCode),
                "CareTaskErrors.NotFound factory code must match CareTaskErrors.NotFoundCode constant.");
            Assert.That(workerNotFoundSample.Code, Is.EqualTo(WorkerErrors.NotFoundCode),
                "WorkerErrors.NotFound factory code must match WorkerErrors.NotFoundCode constant.");
            Assert.That(inspectionNotFoundSample.Code, Is.EqualTo(InspectionResultErrors.NotFoundCode),
                "InspectionResultErrors.NotFound factory code must match InspectionResultErrors.NotFoundCode constant.");
            Assert.That(findingNotFoundSample.Code, Is.EqualTo(FindingErrors.NotFoundCode),
                "FindingErrors.NotFound factory code must match FindingErrors.NotFoundCode constant.");
            Assert.That(harvestGradeNotFoundSample.Code, Is.EqualTo(HarvestGradeErrors.NotFoundCode),
                "HarvestGradeErrors.NotFound factory code must match HarvestGradeErrors.NotFoundCode constant.");
            Assert.That(harvestRecordNotFoundSample.Code, Is.EqualTo(HarvestRecordErrors.NotFoundCode),
                "HarvestRecordErrors.NotFound factory code must match HarvestRecordErrors.NotFoundCode constant.");
            Assert.That(revenueTransactionNotFoundSample.Code, Is.EqualTo(RevenueTransactionErrors.NotFoundCode),
                "RevenueTransactionErrors.NotFound factory code must match RevenueTransactionErrors.NotFoundCode constant.");
            Assert.That(seasonSummaryNotFoundSample.Code, Is.EqualTo(SeasonProductionSummaryErrors.NotFoundCode),
                "SeasonProductionSummaryErrors.NotFound factory code must match SeasonProductionSummaryErrors.NotFoundCode constant.");
            Assert.That(orchardNotFoundSample.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode),
                "MemberOrchardErrors.NotFound factory code must match MemberOrchardErrors.NotFoundCode constant.");
            Assert.That(zoneNotFoundSample.Code, Is.EqualTo(ZoneErrors.NotFoundCode),
                "ZoneErrors.NotFound factory code must match ZoneErrors.NotFoundCode constant.");
            Assert.That(plantingRowNotFoundSample.Code, Is.EqualTo(PlantingRowErrors.NotFoundCode),
                "PlantingRowErrors.NotFound factory code must match PlantingRowErrors.NotFoundCode constant.");
            Assert.That(plantPositionNotFoundSample.Code, Is.EqualTo(PlantPositionErrors.NotFoundCode),
                "PlantPositionErrors.NotFound factory code must match PlantPositionErrors.NotFoundCode constant.");
            Assert.That(layoutVersionNotFoundSample.Code, Is.EqualTo(OrchardLayoutVersionErrors.NotFoundCode),
                "OrchardLayoutVersionErrors.NotFound factory code must match OrchardLayoutVersionErrors.NotFoundCode constant.");
            Assert.That(sourceZoneNotFoundSample.Code, Is.EqualTo(OrchardLayoutVersionErrors.SourceZoneNotFoundInVersionCode),
                "OrchardLayoutVersionErrors.SourceZoneNotFoundInVersion factory code must match OrchardLayoutVersionErrors.SourceZoneNotFoundInVersionCode constant.");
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
            "InventoryItem.ReceiptValueOutOfRange",
            "InventoryItem.ToolPurchaseValueOutOfRange",
            "InventoryItem.AdjustmentValueOutOfRange",
            "InventoryItem.AdjustmentNoChange",
            "InventoryItem.ToolStatusValueOutOfRange",
            "InventoryItem.InvalidPackageSize",
            "InventoryItem.ConversionFactorLocked",
            "InventoryItem.PackageUnitInactive",
            "InventoryItem.DuplicateName",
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
    public void ErrorCatalog_ToolPurchaseValidationCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] expectedCodes =
        [
            InventoryItemValidationCodes.PurchasedAtRequired,
            InventoryItemValidationCodes.PurchasedAtOutOfRange,
            InventoryItemValidationCodes.QuantityRequired,
            InventoryItemValidationCodes.QuantityOutOfRange,
            InventoryItemValidationCodes.AmountRequired,
            InventoryItemValidationCodes.AmountOutOfRange
        ];

        Assert.Multiple(() =>
        {
            foreach (var code in expectedCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain validation code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Application"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("validationErrorItem"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_StockAdjustmentValidationCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] expectedCodes =
        [
            InventoryItemValidationCodes.PhysicalQuantityRequired,
            InventoryItemValidationCodes.PhysicalQuantityOutOfRange,
            InventoryItemValidationCodes.ReasonRequired,
            InventoryItemValidationCodes.ReasonInvalidValue,
            InventoryItemValidationCodes.NoteRequiredForOtherReason
        ];

        Assert.Multiple(() =>
        {
            foreach (var code in expectedCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain validation code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Application"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("validationErrorItem"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_ToolStatusChangeValidationCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] expectedCodes =
        [
            InventoryItemValidationCodes.FromStatusRequired,
            InventoryItemValidationCodes.FromStatusInvalidValue,
            InventoryItemValidationCodes.ToStatusRequired,
            InventoryItemValidationCodes.ToStatusInvalidValue
        ];

        Assert.Multiple(() =>
        {
            foreach (var code in expectedCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain validation code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Application"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("validationErrorItem"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_InventoryMovementHistoryValidationCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] expectedCodes =
        [
            InventoryItemValidationCodes.FromDateOutOfRange,
            InventoryItemValidationCodes.ToDateOutOfRange,
            InventoryItemValidationCodes.ToDateBeforeFromDate
        ];

        Assert.Multiple(() =>
        {
            foreach (var code in expectedCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain validation code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Application"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("validationErrorItem"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_TaskLaborCostValidationCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] expectedCodes =
        [
            CareTaskValidationCodes.OrchardIdRequired,
            CareTaskValidationCodes.IdRequired,
            CareTaskValidationCodes.TotalLaborCostRequired,
            CareTaskValidationCodes.TotalLaborCostOutOfRange,
            CareTaskValidationCodes.LaborCostNoteTooLong,
            CareTaskValidationCodes.CorrectionReasonTooLong,
            CareTaskValidationCodes.RowVersionRequired,
            CareTaskValidationCodes.RowVersionInvalidFormat
        ];

        Assert.Multiple(() =>
        {
            Assert.That(CareTaskValidationCodes.OrchardIdRequired, Is.EqualTo("CareTask.OrchardId.Required"));
            Assert.That(CareTaskValidationCodes.IdRequired, Is.EqualTo("CareTask.Id.Required"));
            Assert.That(CareTaskValidationCodes.TotalLaborCostRequired, Is.EqualTo("CareTask.TotalLaborCost.Required"));
            Assert.That(CareTaskValidationCodes.TotalLaborCostOutOfRange, Is.EqualTo("CareTask.TotalLaborCost.OutOfRange"));
            Assert.That(CareTaskValidationCodes.LaborCostNoteTooLong, Is.EqualTo("CareTask.LaborCostNote.TooLong"));
            Assert.That(CareTaskValidationCodes.CorrectionReasonTooLong, Is.EqualTo("CareTask.CorrectionReason.TooLong"));
            Assert.That(CareTaskValidationCodes.RowVersionRequired, Is.EqualTo("CareTask.RowVersion.Required"));
            Assert.That(CareTaskValidationCodes.RowVersionInvalidFormat, Is.EqualTo("CareTask.RowVersion.InvalidFormat"));

            foreach (var code in expectedCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain validation code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Application"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("validationErrorItem"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_OperationalExpenseValidationCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] expectedCodes =
        [
            OperationalExpenseValidationCodes.OrchardIdRequired,
            OperationalExpenseValidationCodes.IdRequired,
            OperationalExpenseValidationCodes.ExpenseDateRequired,
            OperationalExpenseValidationCodes.AmountRequired,
            OperationalExpenseValidationCodes.AmountOutOfRange,
            OperationalExpenseValidationCodes.CategoryRequired,
            OperationalExpenseValidationCodes.CategoryInvalidValue,
            OperationalExpenseValidationCodes.NoteTooLong,
            OperationalExpenseValidationCodes.RelatedCareTaskIdInvalidValue,
            OperationalExpenseValidationCodes.RelatedZoneIdInvalidValue,
            OperationalExpenseValidationCodes.RelatedCropSeasonIdInvalidValue,
            OperationalExpenseValidationCodes.RelatedTargetMultipleNotAllowed,
            OperationalExpenseValidationCodes.FromDateOutOfRange,
            OperationalExpenseValidationCodes.ToDateOutOfRange,
            OperationalExpenseValidationCodes.ToDateBeforeFromDate
        ];

        Assert.Multiple(() =>
        {
            Assert.That(OperationalExpenseValidationCodes.OrchardIdRequired, Is.EqualTo("OperationalExpense.OrchardId.Required"));
            Assert.That(OperationalExpenseValidationCodes.IdRequired, Is.EqualTo("OperationalExpense.Id.Required"));
            Assert.That(OperationalExpenseValidationCodes.ExpenseDateRequired, Is.EqualTo("OperationalExpense.ExpenseDate.Required"));
            Assert.That(OperationalExpenseValidationCodes.AmountRequired, Is.EqualTo("OperationalExpense.Amount.Required"));
            Assert.That(OperationalExpenseValidationCodes.AmountOutOfRange, Is.EqualTo("OperationalExpense.Amount.OutOfRange"));
            Assert.That(OperationalExpenseValidationCodes.CategoryRequired, Is.EqualTo("OperationalExpense.Category.Required"));
            Assert.That(OperationalExpenseValidationCodes.CategoryInvalidValue, Is.EqualTo("OperationalExpense.Category.InvalidValue"));
            Assert.That(OperationalExpenseValidationCodes.NoteTooLong, Is.EqualTo("OperationalExpense.Note.TooLong"));
            Assert.That(OperationalExpenseValidationCodes.RelatedCareTaskIdInvalidValue, Is.EqualTo("OperationalExpense.RelatedCareTaskId.InvalidValue"));
            Assert.That(OperationalExpenseValidationCodes.RelatedZoneIdInvalidValue, Is.EqualTo("OperationalExpense.RelatedZoneId.InvalidValue"));
            Assert.That(OperationalExpenseValidationCodes.RelatedCropSeasonIdInvalidValue, Is.EqualTo("OperationalExpense.RelatedCropSeasonId.InvalidValue"));
            Assert.That(OperationalExpenseValidationCodes.RelatedTargetMultipleNotAllowed, Is.EqualTo("OperationalExpense.RelatedTarget.MultipleNotAllowed"));
            Assert.That(OperationalExpenseValidationCodes.FromDateOutOfRange, Is.EqualTo("OperationalExpense.FromDate.OutOfRange"));
            Assert.That(OperationalExpenseValidationCodes.ToDateOutOfRange, Is.EqualTo("OperationalExpense.ToDate.OutOfRange"));
            Assert.That(OperationalExpenseValidationCodes.ToDateBeforeFromDate, Is.EqualTo("OperationalExpense.ToDate.BeforeFromDate"));

            foreach (var code in expectedCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain validation code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Application"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("validationErrorItem"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_HarvestGradeValidationCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] expectedCodes =
        [
            HarvestGradeValidationCodes.OrchardIdRequired,
            HarvestGradeValidationCodes.VarietyIdRequired,
            HarvestGradeValidationCodes.IdRequired,
            HarvestGradeValidationCodes.GradeNameRequired,
            HarvestGradeValidationCodes.GradeNameTooLong,
            HarvestGradeValidationCodes.GradeOrderRequired,
            HarvestGradeValidationCodes.GradeOrderOutOfRange,
            HarvestGradeValidationCodes.DescriptionTooLong,
            HarvestGradeValidationCodes.RowVersionRequired,
            HarvestGradeValidationCodes.RowVersionInvalidFormat,
            HarvestGradeValidationCodes.StatusInvalidValue
        ];

        Assert.Multiple(() =>
        {
            Assert.That(HarvestGradeValidationCodes.OrchardIdRequired, Is.EqualTo("HarvestGrade.OrchardId.Required"));
            Assert.That(HarvestGradeValidationCodes.VarietyIdRequired, Is.EqualTo("HarvestGrade.VarietyId.Required"));
            Assert.That(HarvestGradeValidationCodes.IdRequired, Is.EqualTo("HarvestGrade.Id.Required"));
            Assert.That(HarvestGradeValidationCodes.GradeNameRequired, Is.EqualTo("HarvestGrade.GradeName.Required"));
            Assert.That(HarvestGradeValidationCodes.GradeNameTooLong, Is.EqualTo("HarvestGrade.GradeName.TooLong"));
            Assert.That(HarvestGradeValidationCodes.GradeOrderRequired, Is.EqualTo("HarvestGrade.GradeOrder.Required"));
            Assert.That(HarvestGradeValidationCodes.GradeOrderOutOfRange, Is.EqualTo("HarvestGrade.GradeOrder.OutOfRange"));
            Assert.That(HarvestGradeValidationCodes.DescriptionTooLong, Is.EqualTo("HarvestGrade.Description.TooLong"));
            Assert.That(HarvestGradeValidationCodes.RowVersionRequired, Is.EqualTo("HarvestGrade.RowVersion.Required"));
            Assert.That(HarvestGradeValidationCodes.RowVersionInvalidFormat, Is.EqualTo("HarvestGrade.RowVersion.InvalidFormat"));
            Assert.That(HarvestGradeValidationCodes.StatusInvalidValue, Is.EqualTo("HarvestGrade.Status.InvalidValue"));

            foreach (var code in expectedCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain validation code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Application"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("validationErrorItem"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_HarvestRecordValidationCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] expectedCodes =
        [
            HarvestRecordValidationCodes.CropSeasonIdRequired,
            HarvestRecordValidationCodes.IdRequired,
            HarvestRecordValidationCodes.HarvestDateRequired,
            HarvestRecordValidationCodes.HarvestDateInFuture,
            HarvestRecordValidationCodes.MeasurementUnitIdRequired,
            HarvestRecordValidationCodes.EnteredQuantityRequired,
            HarvestRecordValidationCodes.GradeQuantitiesTooMany,
            HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdRequired,
            HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdDuplicate,
            HarvestRecordValidationCodes.GradeQuantitiesQuantityKgRequired,
            HarvestRecordValidationCodes.CorrectionReasonRequired,
            HarvestRecordValidationCodes.CorrectionReasonTooLong,
            HarvestRecordValidationCodes.RowVersionRequired,
            HarvestRecordValidationCodes.RowVersionInvalidFormat
        ];

        Assert.Multiple(() =>
        {
            Assert.That(HarvestRecordValidationCodes.CropSeasonIdRequired, Is.EqualTo("HarvestRecord.CropSeasonId.Required"));
            Assert.That(HarvestRecordValidationCodes.IdRequired, Is.EqualTo("HarvestRecord.Id.Required"));
            Assert.That(HarvestRecordValidationCodes.HarvestDateRequired, Is.EqualTo("HarvestRecord.HarvestDate.Required"));
            Assert.That(HarvestRecordValidationCodes.HarvestDateInFuture, Is.EqualTo("HarvestRecord.HarvestDate.InFuture"));
            Assert.That(HarvestRecordValidationCodes.MeasurementUnitIdRequired, Is.EqualTo("HarvestRecord.MeasurementUnitId.Required"));
            Assert.That(HarvestRecordValidationCodes.EnteredQuantityRequired, Is.EqualTo("HarvestRecord.EnteredQuantity.Required"));
            Assert.That(HarvestRecordValidationCodes.GradeQuantitiesTooMany, Is.EqualTo("HarvestRecord.GradeQuantities.TooMany"));
            Assert.That(HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdRequired, Is.EqualTo("HarvestRecord.GradeQuantitiesHarvestGradeId.Required"));
            Assert.That(HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdDuplicate, Is.EqualTo("HarvestRecord.GradeQuantitiesHarvestGradeId.Duplicate"));
            Assert.That(HarvestRecordValidationCodes.GradeQuantitiesQuantityKgRequired, Is.EqualTo("HarvestRecord.GradeQuantitiesQuantityKg.Required"));
            Assert.That(HarvestRecordValidationCodes.CorrectionReasonRequired, Is.EqualTo("HarvestRecord.CorrectionReason.Required"));
            Assert.That(HarvestRecordValidationCodes.CorrectionReasonTooLong, Is.EqualTo("HarvestRecord.CorrectionReason.TooLong"));
            Assert.That(HarvestRecordValidationCodes.RowVersionRequired, Is.EqualTo("HarvestRecord.RowVersion.Required"));
            Assert.That(HarvestRecordValidationCodes.RowVersionInvalidFormat, Is.EqualTo("HarvestRecord.RowVersion.InvalidFormat"));

            foreach (var code in expectedCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain validation code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Application"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("validationErrorItem"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_OperationalCostSummaryValidationCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] expectedCodes =
        [
            OperationalCostSummaryValidationCodes.OrchardIdRequired,
            OperationalCostSummaryValidationCodes.ScopeRequired,
            OperationalCostSummaryValidationCodes.ScopeInvalidValue,
            OperationalCostSummaryValidationCodes.TargetIdInvalidValue,
            OperationalCostSummaryValidationCodes.FromDateRequired,
            OperationalCostSummaryValidationCodes.ToDateRequired,
            OperationalCostSummaryValidationCodes.FromDateOutOfRange,
            OperationalCostSummaryValidationCodes.ToDateOutOfRange,
            OperationalCostSummaryValidationCodes.ToDateBeforeFromDate
        ];

        Assert.Multiple(() =>
        {
            Assert.That(OperationalCostSummaryValidationCodes.OrchardIdRequired, Is.EqualTo("OperationalCostSummary.OrchardId.Required"));
            Assert.That(OperationalCostSummaryValidationCodes.ScopeRequired, Is.EqualTo("OperationalCostSummary.Scope.Required"));
            Assert.That(OperationalCostSummaryValidationCodes.ScopeInvalidValue, Is.EqualTo("OperationalCostSummary.Scope.InvalidValue"));
            Assert.That(OperationalCostSummaryValidationCodes.TargetIdInvalidValue, Is.EqualTo("OperationalCostSummary.TargetId.InvalidValue"));
            Assert.That(OperationalCostSummaryValidationCodes.FromDateRequired, Is.EqualTo("OperationalCostSummary.FromDate.Required"));
            Assert.That(OperationalCostSummaryValidationCodes.ToDateRequired, Is.EqualTo("OperationalCostSummary.ToDate.Required"));
            Assert.That(OperationalCostSummaryValidationCodes.FromDateOutOfRange, Is.EqualTo("OperationalCostSummary.FromDate.OutOfRange"));
            Assert.That(OperationalCostSummaryValidationCodes.ToDateOutOfRange, Is.EqualTo("OperationalCostSummary.ToDate.OutOfRange"));
            Assert.That(OperationalCostSummaryValidationCodes.ToDateBeforeFromDate, Is.EqualTo("OperationalCostSummary.ToDate.BeforeFromDate"));

            foreach (var code in expectedCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain validation code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Application"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("validationErrorItem"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_MaterialConsumptionValidationCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] expectedCodes =
        [
            MaterialConsumptionValidationCodes.OrchardIdRequired,
            MaterialConsumptionValidationCodes.CropSeasonIdInvalidValue,
            MaterialConsumptionValidationCodes.ZoneIdInvalidValue,
            MaterialConsumptionValidationCodes.InventoryItemIdInvalidValue,
            MaterialConsumptionValidationCodes.FromDateOutOfRange,
            MaterialConsumptionValidationCodes.ToDateOutOfRange,
            MaterialConsumptionValidationCodes.ToDateBeforeFromDate
        ];

        Assert.Multiple(() =>
        {
            Assert.That(MaterialConsumptionValidationCodes.OrchardIdRequired, Is.EqualTo("MaterialConsumption.OrchardId.Required"));
            Assert.That(MaterialConsumptionValidationCodes.CropSeasonIdInvalidValue, Is.EqualTo("MaterialConsumption.CropSeasonId.InvalidValue"));
            Assert.That(MaterialConsumptionValidationCodes.ZoneIdInvalidValue, Is.EqualTo("MaterialConsumption.ZoneId.InvalidValue"));
            Assert.That(MaterialConsumptionValidationCodes.InventoryItemIdInvalidValue, Is.EqualTo("MaterialConsumption.InventoryItemId.InvalidValue"));
            Assert.That(MaterialConsumptionValidationCodes.FromDateOutOfRange, Is.EqualTo("MaterialConsumption.FromDate.OutOfRange"));
            Assert.That(MaterialConsumptionValidationCodes.ToDateOutOfRange, Is.EqualTo("MaterialConsumption.ToDate.OutOfRange"));
            Assert.That(MaterialConsumptionValidationCodes.ToDateBeforeFromDate, Is.EqualTo("MaterialConsumption.ToDate.BeforeFromDate"));

            foreach (var code in expectedCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain validation code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Application"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("validationErrorItem"));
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
            "CropSeason.CrossOrchardExpense",
            "CropSeason.NoActivePlantsInZone",
            "CropSeason.InvalidCareActionInOneTimeDates",
            "CropSeason.InvalidSeasonalStageInExpectedReviewDates",
            "CropSeason.VarietyMismatch",
            "CropSeason.LifecycleStageNotFound"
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
    public void ErrorCatalog_Batch5CareTaskAndFindingCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] expectedBatch5Codes =
        [
            CareTaskErrors.NotFoundCode,
            "CareTask.InvalidStatusTransition",
            "CareTask.ReworkReasonRequired",
            "CareTask.CancellationReasonRequired",
            "CareTask.TreatmentRequired",
            "CareTask.CrossOrchardTarget",
            "CareTask.InvitationNotAllowed",
            "CareTask.InvitationInvalid",
            "CareTask.ExecutionDateOutsideDueWindow",
            "CareTask.PastExecutionDateNotAllowed",
            "CareTask.DetailsLockedAfterStart",
            "CareTask.CropSeasonRequired",
            "CareTask.CropSeasonNotActive",
            "CareTask.ToolQuantityMismatch",
            "CareTask.InvalidResourceQuantity",
            "CareTask.InvalidPlannedQuantity",
            "CareTask.CompletionReportRequired",
            "CareTask.DuplicateAssignment",
            "CareTask.InsufficientMaterialReservation",
            "CareTask.OnlyWorkerCanReportCompletion",
            "CareTask.OnlyOwnerCanVerify",
            "CareTask.InvalidStructuralAdjustmentInterval",
            "CareTask.AmbiguousCarePlanAdjustment",
            WorkerErrors.NotFoundCode,
            "Worker.DuplicatePhoneInOrchard",
            "Worker.InvalidPhone",
            InspectionResultErrors.NotFoundCode,
            "Inspection.InvalidScope",
            "Inspection.FutureDateNotAllowed",
            "Inspection.CrossOrchardTarget",
            FindingErrors.NotFoundCode,
            "Finding.InvalidScope",
            "Finding.AlreadyResolved",
            "Finding.ObservationRequired",
            "Finding.CrossOrchardTarget",
            "OperationalExpense.RelatedCareTaskRequired",
            "OperationalExpense.CareTaskMismatch",
            "OperationalExpense.CrossOrchardCareTask"
        ];

        Assert.Multiple(() =>
        {
            foreach (var code in expectedBatch5Codes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain Batch 5 code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Domain"));
                Assert.That(entry.DefaultHttpStatus, Is.AnyOf(400, 403, 404, 409));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_TaskLaborCostDomainCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        (string Code, int ExpectedStatus)[] expectedCodes =
        [
            ("CareTask.LaborCostNotAllowed", 409),
            ("CareTask.LaborCostCorrectionReasonRequired", 400),
            ("CareTask.LaborCostUnchanged", 400),
            ("CareTask.InvalidLaborCost", 400)
        ];

        Assert.Multiple(() =>
        {
            Assert.That(CareTaskErrors.LaborCostNotAllowed.Code, Is.EqualTo("CareTask.LaborCostNotAllowed"));
            Assert.That(CareTaskErrors.LaborCostCorrectionReasonRequired.Code, Is.EqualTo("CareTask.LaborCostCorrectionReasonRequired"));
            Assert.That(CareTaskErrors.LaborCostUnchanged.Code, Is.EqualTo("CareTask.LaborCostUnchanged"));
            Assert.That(CareTaskErrors.InvalidLaborCost.Code, Is.EqualTo("CareTask.InvalidLaborCost"));

            foreach (var (code, expectedStatus) in expectedCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain UC-074 code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Domain"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(expectedStatus));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_OperationalExpenseDomainCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        (string Code, int ExpectedStatus)[] expectedCodes =
        [
            ("OperationalExpense.RelatedZoneRequired", 400),
            ("OperationalExpense.ZoneMismatch", 400),
            ("OperationalExpense.CrossOrchardZone", 400),
            ("OperationalExpense.RelatedCropSeasonRequired", 400),
            ("OperationalExpense.CropSeasonMismatch", 400),
            ("OperationalExpense.CropSeasonOrchardUnverifiable", 400),
            ("OperationalExpense.RelatedCareTaskCancelled", 409)
        ];

        Assert.Multiple(() =>
        {
            Assert.That(OperationalExpenseErrors.RelatedZoneRequired.Code, Is.EqualTo("OperationalExpense.RelatedZoneRequired"));
            Assert.That(OperationalExpenseErrors.ZoneMismatch.Code, Is.EqualTo("OperationalExpense.ZoneMismatch"));
            Assert.That(OperationalExpenseErrors.CrossOrchardZone.Code, Is.EqualTo("OperationalExpense.CrossOrchardZone"));
            Assert.That(OperationalExpenseErrors.RelatedCropSeasonRequired.Code, Is.EqualTo("OperationalExpense.RelatedCropSeasonRequired"));
            Assert.That(OperationalExpenseErrors.CropSeasonMismatch.Code, Is.EqualTo("OperationalExpense.CropSeasonMismatch"));
            Assert.That(OperationalExpenseErrors.CropSeasonOrchardUnverifiable.Code, Is.EqualTo("OperationalExpense.CropSeasonOrchardUnverifiable"));
            Assert.That(OperationalExpenseErrors.RelatedCareTaskCancelled.Code, Is.EqualTo("OperationalExpense.RelatedCareTaskCancelled"));

            foreach (var (code, expectedStatus) in expectedCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain UC-075 code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Domain"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(expectedStatus));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_HarvestGradeConfigurationDomainCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        (string Code, int ExpectedStatus)[] expectedCodes =
        [
            ("HarvestGrade.AlreadyRetired", 409),
            ("HarvestGrade.LimitExceeded", 409)
        ];

        Assert.Multiple(() =>
        {
            Assert.That(HarvestGradeErrors.AlreadyRetired.Code, Is.EqualTo("HarvestGrade.AlreadyRetired"));
            Assert.That(HarvestGradeErrors.LimitExceeded.Code, Is.EqualTo("HarvestGrade.LimitExceeded"));

            foreach (var (code, expectedStatus) in expectedCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain UC-078 code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Domain"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(expectedStatus));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_RecordHarvestDomainCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        (string Code, int ExpectedStatus)[] expectedCodes =
        [
            ("HarvestRecord.HarvestDateBeforeSeasonStart", 400),
            ("HarvestRecord.MeasurementUnitInactive", 409),
            ("HarvestRecord.SeasonClosed", 409)
        ];

        Assert.Multiple(() =>
        {
            Assert.That(HarvestRecordErrors.HarvestDateBeforeSeasonStart.Code, Is.EqualTo("HarvestRecord.HarvestDateBeforeSeasonStart"));
            Assert.That(HarvestRecordErrors.MeasurementUnitInactive.Code, Is.EqualTo("HarvestRecord.MeasurementUnitInactive"));
            Assert.That(HarvestRecordErrors.SeasonClosed.Type, Is.EqualTo(ErrorType.Conflict));

            foreach (var (code, expectedStatus) in expectedCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain UC-079 code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Domain"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(expectedStatus));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_Batch6HarvestAndRevenueCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] expectedBatch6Codes =
        [
            HarvestGradeErrors.NotFoundCode,
            HarvestGradeErrors.DuplicateNameCode,
            HarvestGradeErrors.InvalidStatusTransitionCode,
            HarvestGradeErrors.CannotDeleteReferencedCode,
            HarvestGradeErrors.InvalidOrderCode,
            HarvestGradeErrors.OrchardOwnershipMismatchCode,
            HarvestGradeErrors.MemberOrchardIdRequiredCode,
            HarvestGradeErrors.VarietyIdRequiredCode,
            HarvestGradeErrors.GradeNameRequiredCode,
            HarvestGradeErrors.GradeNameExceedsLengthCode,
            HarvestGradeErrors.DescriptionExceedsLengthCode,
            HarvestRecordErrors.NotFoundCode,
            HarvestRecordErrors.OrchardOwnershipMismatchCode,
            HarvestRecordErrors.InvalidMassUnitCode,
            HarvestRecordErrors.EnteredQuantityMustBePositiveCode,
            HarvestRecordErrors.EnteredQuantityScaleExceededCode,
            HarvestRecordErrors.EnteredQuantityExceedsAllowedRangeCode,
            HarvestRecordErrors.NormalizedQuantityOverflowCode,
            HarvestRecordErrors.GradeQuantityMustBePositiveCode,
            HarvestRecordErrors.GradeQuantityScaleExceededCode,
            HarvestRecordErrors.GradeQuantityExceedsAllowedRangeCode,
            HarvestRecordErrors.DiscardedQuantityMustBeNonNegativeCode,
            HarvestRecordErrors.DiscardedQuantityScaleExceededCode,
            HarvestRecordErrors.DiscardedQuantityExceedsAllowedRangeCode,
            HarvestRecordErrors.AccumulationOverflowCode,
            HarvestRecordErrors.ExceedsTotalHarvestedCode,
            HarvestRecordErrors.GradeCrossOrchardNotAllowedCode,
            HarvestRecordErrors.GradeVarietyMismatchCode,
            HarvestRecordErrors.RetiredGradeNotAllowedForNewSelectionCode,
            HarvestRecordErrors.ZoneMismatchCropSeasonCode,
            HarvestRecordErrors.CorrectionReasonRequiredCode,
            HarvestRecordErrors.SeasonClosedCode,
            HarvestRecordErrors.CropSeasonIdRequiredCode,
            HarvestRecordErrors.CropSeasonRequiredCode,
            HarvestRecordErrors.CropSeasonIdMismatchCode,
            HarvestRecordErrors.ZoneIdRequiredCode,
            HarvestRecordErrors.ZoneContextRequiredCode,
            HarvestRecordErrors.MeasurementUnitIdRequiredCode,
            HarvestRecordErrors.CorrectionReasonExceedsLengthCode,
            HarvestGradeQuantityErrors.HarvestRecordIdRequiredCode,
            HarvestGradeQuantityErrors.HarvestGradeIdRequiredCode,
            RevenueTransactionErrors.NotFoundCode,
            RevenueTransactionErrors.AmountMustBeGreaterThanZeroCode,
            RevenueTransactionErrors.AmountScaleExceededCode,
            RevenueTransactionErrors.AmountExceedsAllowedRangeCode,
            RevenueTransactionErrors.TransactionDateRequiredCode,
            RevenueTransactionErrors.ZoneMismatchCropSeasonCode,
            RevenueTransactionErrors.GradeRetiredOrNotFoundCode,
            RevenueTransactionErrors.OrchardOwnershipMismatchCode,
            RevenueTransactionErrors.CropSeasonIdRequiredCode,
            RevenueTransactionErrors.CropSeasonRequiredCode,
            RevenueTransactionErrors.CropSeasonIdMismatchCode,
            RevenueTransactionErrors.ZoneIdRequiredCode,
            RevenueTransactionErrors.ZoneContextRequiredCode,
            RevenueTransactionErrors.HarvestGradeRequiredCode,
            RevenueTransactionErrors.HarvestGradeIdMismatchCode,
            RevenueTransactionErrors.InvalidRevenueSourceCode,
            RevenueTransactionErrors.QuantityMustBePositiveCode,
            RevenueTransactionErrors.QuantityScaleExceededCode,
            RevenueTransactionErrors.QuantityExceedsAllowedRangeCode,
            RevenueTransactionErrors.UnitPriceMustBePositiveCode,
            RevenueTransactionErrors.UnitPriceScaleExceededCode,
            RevenueTransactionErrors.UnitPriceExceedsAllowedRangeCode,
            RevenueTransactionErrors.ReferenceExceedsLengthCode,
            RevenueTransactionErrors.NoteExceedsLengthCode,
            SeasonProductionSummaryErrors.NotFoundCode,
            SeasonProductionSummaryErrors.NoHarvestRecordsCode,
            SeasonProductionSummaryErrors.AlreadyPublishedCode,
            SeasonProductionSummaryErrors.PublisherUnauthorizedCode,
            SeasonProductionSummaryErrors.CropSeasonIdRequiredCode,
            SeasonProductionSummaryErrors.PublishedByUserIdRequiredCode,
            SeasonProductionSummaryErrors.TotalYieldMustBePositiveCode,
            SeasonProductionSummaryErrors.TotalYieldScaleExceededCode,
            SeasonProductionSummaryErrors.TotalYieldExceedsAllowedRangeCode,
            SeasonProductionSummaryGradesErrors.SummaryIdRequiredCode,
            SeasonProductionSummaryGradesErrors.GradeIdRequiredCode,
            SeasonProductionSummaryGradesErrors.GradeNameRequiredCode,
            SeasonProductionSummaryGradesErrors.GradeNameExceedsLengthCode,
            SeasonProductionSummaryGradesErrors.QuantityMustBePositiveCode,
            SeasonProductionSummaryGradesErrors.QuantityScaleExceededCode,
            SeasonProductionSummaryGradesErrors.QuantityExceedsAllowedRangeCode
        ];

        Assert.Multiple(() =>
        {
            foreach (var code in expectedBatch6Codes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain Batch 6 code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Domain"));
                if (code == SeasonProductionSummaryErrors.PublisherUnauthorizedCode)
                {
                    Assert.That(entry.DefaultHttpStatus, Is.EqualTo(403));
                }
                else
                {
                    Assert.That(entry.DefaultHttpStatus, Is.AnyOf(400, 404, 409));
                }
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_Batch7SupplyChainCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] expectedBatch7Codes =
        [
            InputCampaignErrors.NotFoundCode,
            InputCampaignErrors.InvalidOfferedQuantityCode,
            InputCampaignErrors.CannotPublishWithoutItemsOrValidDeadlineCode,
            InputCampaignErrors.CampaignNotOpenCode,
            InputCampaignErrors.RegistrationDeadlineExpiredCode,
            InputCampaignErrors.CampaignNotReadyForPurchaseCode,
            InputCampaignErrors.CampaignAlreadyClosedCode,
            InputCampaignErrors.ContextResolutionFailedCode,
            CampaignItemErrors.NotFoundCode,
            CampaignItemErrors.PurchasedQuantityAndPriceRequiredCode,
            CampaignItemErrors.AllocationExceedsPurchasedQuantityCode,
            CampaignItemErrors.ContextResolutionFailedCode,
            InputDemandErrors.NotFoundCode,
            InputDemandErrors.QuantityMustBePositiveCode,
            InputDemandErrors.NegativeAllocatedQuantityCode,
            InputDemandErrors.DemandAlreadySubmittedCode,
            SupplierDeliveryErrors.NotFoundCode,
            SupplierDeliveryErrors.ExcessDeliveryNoteRequiredCode,
            SupplierDeliveryErrors.ReceivedQuantityMustBePositiveCode,
            SupplierDeliveryErrors.InvalidPriorReceivedQuantityCode,
            SupplierDeliveryErrors.ExcessReceiptConfirmationRequiredCode,
            InputHandoverErrors.NotFoundCode,
            InputHandoverErrors.HandoverExceedsAllocationCode,
            InputHandoverErrors.HandoverExceedsAvailableStockCode,
            InputHandoverErrors.InvalidHandoverStatusCode,
            InputHandoverErrors.ReceivedQuantityRequiredCode,
            InputHandoverErrors.DiscrepancyReasonRequiredCode,
            OutputContractErrors.NotFoundCode,
            OutputContractErrors.ExpiryDatePrecedesSigningCode,
            OutputContractErrors.ContractAlreadyCompletedCode,
            OutputContractErrors.ContractCompletionConditionsNotMetCode,
            ContractItemErrors.NotFoundCode,
            ContractItemErrors.QualityCriteriaRequiredCode,
            OrchardSupplyRequestErrors.NotFoundCode,
            OrchardSupplyRequestErrors.InvalidStatusTransitionCode,
            SupplyRequestItemErrors.NotFoundCode,
            SupplyRequestItemErrors.ResponseDeadlineExceedsDeliveryCode,
            SupplyRequestItemErrors.QualityCriteriaRequiredCode,
            OutputCommitmentErrors.NotFoundCode,
            OutputCommitmentErrors.ResponseDeadlineExpiredCode,
            OutputCommitmentErrors.QuantityMustBePositiveCode,
            ContractAllocationErrors.NotFoundCode,
            ContractAllocationErrors.NegativeAllocatedQuantityCode,
            SupplementaryRequestErrors.NotFoundCode,
            SupplementaryRequestErrors.ShortageConditionNotMetCode,
            SupplementaryRequestErrors.AdditionalQuantityMustBePositiveCode,
            DeliveryLotErrors.NotFoundCode,
            DeliveryLotErrors.OrchardNotEligibleForDeliveryCode,
            DeliveryLotErrors.ContextResolutionFailedCode,
            DeliveryLotErrors.OriginOrchardMismatchCode,
            DeliveryLotErrors.HarvestRecordMismatchCode,
            DeliveryLotErrors.SupplementaryRequestMismatchCode,
            DeliveryLotErrors.MassConservationViolationCode,
            DeliveryLotErrors.RejectionReasonRequiredCode,
            DeliveryLotErrors.DeliveredQuantityMustBePositiveCode,
            DeliveryLotErrors.InvalidStatusForInspectionCode,
            DeliveryLotErrors.QualityResultRequiredCode
        ];

        Assert.Multiple(() =>
        {
            foreach (var code in expectedBatch7Codes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain Batch 7 code '{code}'.");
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
                Assert.That(_twoSegmentRegex.IsMatch(code), Is.True,
                    $"{entry.Layer} code '{code}' must follow 2-segment format {{Aggregate}}.{{RuleName}}.");
            }
            else if (entry.Layer == "Application")
            {
                if (code == ValidationErrorCodes.UnknownRule || code == ValidationErrorCodes.ValidationFailed)
                {
                    Assert.That(_twoSegmentRegex.IsMatch(code), Is.True,
                        $"Framework validation code '{code}' follows 2-segment format.");
                }
                else
                {
                    Assert.That(_threeSegmentRegex.IsMatch(code), Is.True,
                        $"Application validation code '{code}' must follow 3-segment format {{Aggregate}}.{{Field}}.{{Rule}}.");
                }
            }
        }
    }

    [Test]
    public void ErrorCatalog_WorkerPortalCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] domainCodes =
        [
            WorkerPortalErrors.TaskAlreadyAssigned.Code,
            WorkerPortalErrors.InvitationRejected.Code,
            WorkerPortalErrors.InvitationNotFound.Code,
            WorkerPortalErrors.CredentialRejected.Code,
            WorkerPortalErrors.RequestNotFound.Code,
            WorkerPortalErrors.RequestNotPending.Code,
            WorkerPortalErrors.RequestExpired.Code,
            WorkerPortalErrors.RejoinNotReady.Code,
            WorkerPortalErrors.RejoinDenied.Code,
            WorkerPortalErrors.JoinIntentMismatch.Code,
            WorkerPortalErrors.AdmissionReceiptUnavailable.Code,
            WorkerPortalErrors.AdmissionSeatBusy.Code,
            WorkerPortalErrors.AdmissionRequiresExplicitRejoin.Code,
            WorkerPortalErrors.CompletionRecordNotFound.Code,
            WorkerPortalErrors.SecurityStateUnavailable.Code,
            WorkerPortalErrors.RateLimitUnavailable.Code,
            WorkerPortalErrors.CoordinationUnavailable.Code,
            WorkerPortalErrors.CommitAmbiguous.Code,
            WorkerPortalErrors.ProjectionUnavailable.Code
        ];

        string[] apiCodes =
        [
            HQSCare.Api.Errors.WorkerPortalApiErrorCodes.DuplicateField,
            HQSCare.Api.Errors.WorkerPortalApiErrorCodes.UnknownField
        ];

        string[] validationCodes =
        [
            WorkerPortalValidationCodes.TaskIdRequired,
            WorkerPortalValidationCodes.RequestIdRequired,
            WorkerPortalValidationCodes.PhotoIdRequired,
            WorkerPortalValidationCodes.HistoryOrdinalInvalid,
            WorkerPortalValidationCodes.PageNumberOutOfRange,
            WorkerPortalValidationCodes.PageSizeOutOfRange,
            WorkerPortalValidationCodes.PageWindowExceeded,
            WorkerPortalValidationCodes.HistoryRowVersionRequired,
            WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat,
            WorkerPortalValidationCodes.CompletionTextFieldInvalid,
            WorkerPortalValidationCodes.RequestRowVersionRequired,
            WorkerPortalValidationCodes.RequestRowVersionInvalidFormat,
            WorkerPortalValidationCodes.TaskRowVersionRequired,
            WorkerPortalValidationCodes.TaskRowVersionInvalidFormat,
            WorkerPortalValidationCodes.SelectedWorkerIdRequired,
            WorkerPortalValidationCodes.AdmissionReceiptIdRequired,
            WorkerPortalValidationCodes.AdmissionReceiptIdTooLong,
            WorkerPortalValidationCodes.NameRequired,
            WorkerPortalValidationCodes.NameMaxLength,
            WorkerPortalValidationCodes.PhoneNumberRequired,
            WorkerPortalValidationCodes.PhoneNumberMaxLength,
            WorkerPortalValidationCodes.NoteRequired,
            WorkerPortalValidationCodes.NoteMaxLength,
            WorkerPortalValidationCodes.IssueFlagRequired,
            WorkerPortalValidationCodes.IssueFlagInvalid,
            WorkerPortalValidationCodes.PhotoAttachmentIdsInvalidItem,
            WorkerPortalValidationCodes.PhotoAttachmentIdsDuplicate,
            WorkerPortalValidationCodes.BodyNotAllowed
        ];

        Assert.Multiple(() =>
        {
            foreach (var code in domainCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Missing WorkerPortal Domain code '{code}'.");
                Assert.That(catalog[code].Layer, Is.EqualTo("Domain"));
            }

            foreach (var code in apiCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Missing WorkerPortal Api code '{code}'.");
                Assert.That(catalog[code].Layer, Is.EqualTo("Api"));
            }

            foreach (var code in validationCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Missing WorkerPortal Application code '{code}'.");
                Assert.That(catalog[code].Layer, Is.EqualTo("Application"));
            }
        });
    }

    [Test]
    public void ErrorCatalog_StorageAndPhotoValidationCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        (string Code, int HttpStatus)[] expectedStorageCodes =
        [
            (StorageErrors.BlobUnavailable.Code, 503),
            (StorageErrors.DecoderBusy.Code, 503),
            (StorageErrors.IngressBusy.Code, 503),
            (StorageErrors.CapacityUnknownOrExceeded.Code, 503),
            (StorageErrors.DailyIngestionCeilingExceeded.Code, 429),
            (StorageErrors.LockTimeout.Code, 503),
            (StorageErrors.LockCancelled.Code, 503),
            (StorageErrors.LockFailed.Code, 500),
            (StorageErrors.DatabaseUnavailable.Code, 503),
            (StorageErrors.CommitAmbiguous.Code, 503)
        ];

        string[] expectedPhotoValidationCodes =
        [
            CareTaskValidationCodes.PhotoAttachmentIdsRequired,
            CareTaskValidationCodes.PhotoAttachmentIdsExceedsLimit,
            CareTaskValidationCodes.CompletionNotesMaxLength,
            CareTaskValidationCodes.FileSourceRequired
        ];

        Assert.Multiple(() =>
        {
            foreach (var (code, expectedStatus) in expectedStorageCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Missing Storage Domain code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Domain"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(expectedStatus));
                Assert.That(entry.DefaultLocation, Is.EqualTo("errorCode"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }

            foreach (var code in expectedPhotoValidationCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Missing CareTask photo validation code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Application"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("validationErrorItem"));
            }
        });
    }

    [Test]
    public void ErrorCatalog_Uc049SeasonalCarePlanAdjustmentCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        (string Code, int HttpStatus)[] expectedDomainCodes =
        [
            (CropSeasonErrors.AdjustmentAlreadyExistsForDate.Code, 400),
            (CropSeasonErrors.BackdatedAdjustmentConflict.Code, 409),
            (CropSeasonErrors.AdjustmentChainBlocked.Code, 409),
            (CropSeasonErrors.AdjustmentBacklogPending.Code, 409),
            (CropSeasonErrors.CarePlanReadLimitExceeded.Code, 409),
            (CropSeasonErrors.InvalidAdjustmentPayload.Code, 400),
            (CropSeasonErrors.TargetStageMismatch.Code, 400),
            (CropSeasonErrors.InvalidCycleIntervalDays.Code, 400),
            (CropSeasonErrors.OneTimeDateNotAllowedForRecurring.Code, 400),
            (CropSeasonErrors.CycleIntervalNotAllowedForOneTime.Code, 400),
            (CropSeasonErrors.AppliedTimestampRequired.Code, 400),
            (CropSeasonErrors.InvalidAdjustmentStatusTransition.Code, 409),
            (CropSeasonErrors.InvalidFailureErrorCode.Code, 400),
            (CropSeasonErrors.AdjustmentOrderViolation.Code, 409),
            (CropSeasonErrors.NoCarePlanCode, 404)
        ];

        string[] expectedValidationCodes =
        [
            AdjustCarePlanValidationCodes.CareActionIdRequired,
            AdjustCarePlanValidationCodes.AdjustedRuleRequired,
            AdjustCarePlanValidationCodes.AdjustedRuleTooLong,
            AdjustCarePlanValidationCodes.ReasonRequired,
            AdjustCarePlanValidationCodes.ReasonTooLong,
            AdjustCarePlanValidationCodes.EffectiveDateRequired,
            AdjustCarePlanValidationCodes.NewCycleIntervalDaysPositive,
            AdjustCarePlanValidationCodes.NewOneTimeDateInvalidValue,
            AdjustCarePlanValidationCodes.AdjustmentPayloadMutuallyExclusive,
            AdjustCarePlanValidationCodes.LimitOutOfRange,
            AdjustCarePlanValidationCodes.CursorInvalidFormat
        ];

        Assert.Multiple(() =>
        {
            foreach (var (code, expectedStatus) in expectedDomainCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain UC-049 Domain code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Domain"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(expectedStatus));
                Assert.That(entry.DefaultLocation, Is.EqualTo("errorCode"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }

            foreach (var code in expectedValidationCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain UC-049 Validation code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Application"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("validationErrorItem"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_CareScheduleCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] validationCodes =
        [
            CommonValidationCodes.OrchardIdInvalid,
            CommonValidationCodes.CropSeasonIdInvalid,
            CommonValidationCodes.ZoneIdInvalid,
            CommonValidationCodes.StageIdInvalid,
            CommonValidationCodes.PageNumberOutOfRange,
            CommonValidationCodes.PageSizeOutOfRange,
            CareScheduleValidationCodes.DateRangeInvalid,
            CareScheduleValidationCodes.CareTypeInvalid,
            CareScheduleValidationCodes.StatusInvalid,
            CareScheduleValidationCodes.OperationalStateInvalid
        ];

        Assert.Multiple(() =>
        {
            Assert.That(CareScheduleErrors.ConsistentReadUnavailable.Code, Is.EqualTo("CareSchedule.ConsistentReadUnavailable"));
            Assert.That(catalog.ContainsKey(CareScheduleErrors.ConsistentReadUnavailable.Code), Is.True,
                "Error catalog must contain CareSchedule.ConsistentReadUnavailable.");

            var domainEntry = catalog[CareScheduleErrors.ConsistentReadUnavailable.Code];
            Assert.That(domainEntry.Layer, Is.EqualTo("Domain"));
            Assert.That(domainEntry.DefaultHttpStatus, Is.EqualTo(503));
            Assert.That(domainEntry.DefaultLocation, Is.EqualTo("errorCode"));
            Assert.That(domainEntry.Description, Is.EqualTo("Consistent read snapshot isolation is unavailable."));
            Assert.That(domainEntry.Conditions, Is.Not.Null.And.Not.Empty);
            Assert.That(domainEntry.Distinctions, Is.Not.Null.And.Not.Empty);

            foreach (var code in validationCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain validation code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Application"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("validationErrorItem"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_StageReviewDomainAndValidationCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] domainCodes =
        [
            CropSeasonErrors.BaselineLifecycleRequired.Code,
            CropSeasonErrors.BaselineLifecycleMismatch.Code,
            CropSeasonErrors.SeasonalStageNotFound.Code
        ];

        string[] validationCodes =
        [
            CropSeasonValidationCodes.StageIdRequired,
            CropSeasonValidationCodes.ReviewDateRequired,
            CropSeasonValidationCodes.ObservationsRequired,
            CropSeasonValidationCodes.ObservationsTooLong,
            CropSeasonValidationCodes.DecisionRequired,
            CropSeasonValidationCodes.DecisionInvalid,
            CropSeasonValidationCodes.ReasonRequired,
            CropSeasonValidationCodes.ReasonTooLong,
            CropSeasonValidationCodes.NextReviewDateRequired,
            CropSeasonValidationCodes.NextReviewDateInvalid
        ];

        Assert.Multiple(() =>
        {
            foreach (var code in domainCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain UC-050 domain code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Domain"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("errorCode"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }

            foreach (var code in validationCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain UC-050 validation code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Application"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("validationErrorItem"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_Issue56InspectionsAndFindingsValidationCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        string[] expectedCodes =
        [
            CommonValidationCodes.OrchardIdInvalid,
            CommonValidationCodes.InspectionIdInvalid,
            CommonValidationCodes.FindingIdInvalid,
            CommonValidationCodes.PageNumberOutOfRange,
            CommonValidationCodes.PageSizeOutOfRange,
            CareTaskValidationCodes.ExecutionDatePastDateNotAllowed,
            CareTaskValidationCodes.TreatmentRequired,
            CareTaskValidationCodes.TreatmentTooLong,
            CareTaskValidationCodes.FindingRowVersionRequired,
            CareTaskValidationCodes.FindingRowVersionInvalidFormat,
            InspectionValidationCodes.DateRequired,
            InspectionValidationCodes.ScopeRequired,
            InspectionValidationCodes.ScopeInvalid,
            InspectionValidationCodes.ResultRequired,
            InspectionValidationCodes.ResultInvalid,
            InspectionValidationCodes.TargetScopeInvalidTarget,
            InspectionValidationCodes.TargetZoneIdInvalid,
            InspectionValidationCodes.TargetRowIdInvalid,
            InspectionValidationCodes.TargetPlantIdInvalid,
            InspectionValidationCodes.PlannedCareActionIdInvalid,
            InspectionValidationCodes.NotesTooLong,
            InspectionValidationCodes.DateRangeInvalid,
            FindingValidationCodes.RecordedDateRequired,
            FindingValidationCodes.RecordedDateFutureDateNotAllowed,
            FindingValidationCodes.ScopeRequired,
            FindingValidationCodes.ScopeInvalid,
            FindingValidationCodes.AffectedScopeInvalidTarget,
            FindingValidationCodes.AffectedZoneIdInvalid,
            FindingValidationCodes.AffectedRowIdInvalid,
            FindingValidationCodes.AffectedPlantIdInvalid,
            FindingValidationCodes.InspectionResultIdInvalid,
            FindingValidationCodes.DescriptionRequired,
            FindingValidationCodes.DescriptionTooLong,
            FindingValidationCodes.NotesTooLong,
            FindingValidationCodes.ObservationDateRequired,
            FindingValidationCodes.ObservationDateFutureDateNotAllowed,
            FindingValidationCodes.ObservationRequired,
            FindingValidationCodes.ObservationTooLong,
            FindingValidationCodes.ResolvedDateRequired,
            FindingValidationCodes.ResolvedDateFutureDateNotAllowed,
            FindingValidationCodes.RowVersionRequired,
            FindingValidationCodes.RowVersionInvalidFormat,
            FindingValidationCodes.StatusInvalid,
            FindingValidationCodes.DateRangeInvalid,
            FindingValidationCodes.StatusFilterConflicting
        ];

        Assert.Multiple(() =>
        {
            Assert.That(CommonValidationCodes.OrchardIdInvalid, Is.EqualTo("Common.OrchardId.Invalid"));
            Assert.That(CommonValidationCodes.InspectionIdInvalid, Is.EqualTo("Common.InspectionId.Invalid"));
            Assert.That(CommonValidationCodes.FindingIdInvalid, Is.EqualTo("Common.FindingId.Invalid"));
            Assert.That(CommonValidationCodes.PageNumberOutOfRange, Is.EqualTo("Common.PageNumber.OutOfRange"));
            Assert.That(CommonValidationCodes.PageSizeOutOfRange, Is.EqualTo("Common.PageSize.OutOfRange"));
            Assert.That(CareTaskValidationCodes.ExecutionDatePastDateNotAllowed, Is.EqualTo("CareTask.ExecutionDate.PastDateNotAllowed"));
            Assert.That(CareTaskValidationCodes.TreatmentRequired, Is.EqualTo("CareTask.Treatment.Required"));
            Assert.That(CareTaskValidationCodes.TreatmentTooLong, Is.EqualTo("CareTask.Treatment.TooLong"));
            Assert.That(CareTaskValidationCodes.FindingRowVersionRequired, Is.EqualTo("CareTask.FindingRowVersion.Required"));
            Assert.That(CareTaskValidationCodes.FindingRowVersionInvalidFormat, Is.EqualTo("CareTask.FindingRowVersion.InvalidFormat"));
            Assert.That(InspectionValidationCodes.DateRequired, Is.EqualTo("Inspection.Date.Required"));
            Assert.That(InspectionValidationCodes.ScopeRequired, Is.EqualTo("Inspection.Scope.Required"));
            Assert.That(InspectionValidationCodes.ScopeInvalid, Is.EqualTo("Inspection.Scope.Invalid"));
            Assert.That(InspectionValidationCodes.ResultRequired, Is.EqualTo("Inspection.Result.Required"));
            Assert.That(InspectionValidationCodes.ResultInvalid, Is.EqualTo("Inspection.Result.Invalid"));
            Assert.That(InspectionValidationCodes.TargetScopeInvalidTarget, Is.EqualTo("Inspection.TargetScope.InvalidTarget"));
            Assert.That(InspectionValidationCodes.TargetZoneIdInvalid, Is.EqualTo("Inspection.TargetZoneId.Invalid"));
            Assert.That(InspectionValidationCodes.TargetRowIdInvalid, Is.EqualTo("Inspection.TargetRowId.Invalid"));
            Assert.That(InspectionValidationCodes.TargetPlantIdInvalid, Is.EqualTo("Inspection.TargetPlantId.Invalid"));
            Assert.That(InspectionValidationCodes.PlannedCareActionIdInvalid, Is.EqualTo("Inspection.PlannedCareActionId.Invalid"));
            Assert.That(InspectionValidationCodes.NotesTooLong, Is.EqualTo("Inspection.Notes.TooLong"));
            Assert.That(InspectionValidationCodes.DateRangeInvalid, Is.EqualTo("Inspection.DateRange.Invalid"));
            Assert.That(FindingValidationCodes.RecordedDateRequired, Is.EqualTo("Finding.RecordedDate.Required"));
            Assert.That(FindingValidationCodes.RecordedDateFutureDateNotAllowed, Is.EqualTo("Finding.RecordedDate.FutureDateNotAllowed"));
            Assert.That(FindingValidationCodes.ScopeRequired, Is.EqualTo("Finding.Scope.Required"));
            Assert.That(FindingValidationCodes.ScopeInvalid, Is.EqualTo("Finding.Scope.Invalid"));
            Assert.That(FindingValidationCodes.AffectedScopeInvalidTarget, Is.EqualTo("Finding.AffectedScope.InvalidTarget"));
            Assert.That(FindingValidationCodes.AffectedZoneIdInvalid, Is.EqualTo("Finding.AffectedZoneId.Invalid"));
            Assert.That(FindingValidationCodes.AffectedRowIdInvalid, Is.EqualTo("Finding.AffectedRowId.Invalid"));
            Assert.That(FindingValidationCodes.AffectedPlantIdInvalid, Is.EqualTo("Finding.AffectedPlantId.Invalid"));
            Assert.That(FindingValidationCodes.InspectionResultIdInvalid, Is.EqualTo("Finding.InspectionResultId.Invalid"));
            Assert.That(FindingValidationCodes.DescriptionRequired, Is.EqualTo("Finding.Description.Required"));
            Assert.That(FindingValidationCodes.DescriptionTooLong, Is.EqualTo("Finding.Description.TooLong"));
            Assert.That(FindingValidationCodes.NotesTooLong, Is.EqualTo("Finding.Notes.TooLong"));
            Assert.That(FindingValidationCodes.ObservationDateRequired, Is.EqualTo("Finding.ObservationDate.Required"));
            Assert.That(FindingValidationCodes.ObservationDateFutureDateNotAllowed, Is.EqualTo("Finding.ObservationDate.FutureDateNotAllowed"));
            Assert.That(FindingValidationCodes.ObservationRequired, Is.EqualTo("Finding.Observation.Required"));
            Assert.That(FindingValidationCodes.ObservationTooLong, Is.EqualTo("Finding.Observation.TooLong"));
            Assert.That(FindingValidationCodes.ResolvedDateRequired, Is.EqualTo("Finding.ResolvedDate.Required"));
            Assert.That(FindingValidationCodes.ResolvedDateFutureDateNotAllowed, Is.EqualTo("Finding.ResolvedDate.FutureDateNotAllowed"));
            Assert.That(FindingValidationCodes.RowVersionRequired, Is.EqualTo("Finding.RowVersion.Required"));
            Assert.That(FindingValidationCodes.RowVersionInvalidFormat, Is.EqualTo("Finding.RowVersion.InvalidFormat"));
            Assert.That(FindingValidationCodes.StatusInvalid, Is.EqualTo("Finding.Status.Invalid"));
            Assert.That(FindingValidationCodes.DateRangeInvalid, Is.EqualTo("Finding.DateRange.Invalid"));
            Assert.That(FindingValidationCodes.StatusFilterConflicting, Is.EqualTo("Finding.StatusFilter.Conflicting"));

            foreach (var code in expectedCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain validation code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Application"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("validationErrorItem"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_Issue68FindingPhotoCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        (string Code, string Layer, int ExpectedStatus, string ExpectedLocation)[] expected =
        [
            (FindingErrors.PhotoNotFoundCode, "Domain", 404, "errorCode"),
            (FindingErrors.TooManyPhotos.Code, "Domain", 400, "errorCode"),
            (FindingValidationCodes.OrchardIdRequired, "Application", 400, "validationErrorItem"),
            (FindingValidationCodes.FindingIdRequired, "Application", 400, "validationErrorItem"),
            (FindingValidationCodes.PhotoIdRequired, "Application", 400, "validationErrorItem"),
            (FindingValidationCodes.PhotoFileRequired, "Application", 400, "validationErrorItem")
        ];

        Assert.Multiple(() =>
        {
            Assert.That(FindingErrors.PhotoNotFoundCode, Is.EqualTo("Finding.PhotoNotFound"));
            Assert.That(FindingErrors.TooManyPhotos.Code, Is.EqualTo("Finding.TooManyPhotos"));
            Assert.That(FindingValidationCodes.OrchardIdRequired, Is.EqualTo("Finding.OrchardId.Required"));
            Assert.That(FindingValidationCodes.FindingIdRequired, Is.EqualTo("Finding.FindingId.Required"));
            Assert.That(FindingValidationCodes.PhotoIdRequired, Is.EqualTo("Finding.PhotoId.Required"));
            Assert.That(FindingValidationCodes.PhotoFileRequired, Is.EqualTo("Finding.PhotoFile.Required"));

            foreach (var (code, layer, status, location) in expected)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Error catalog must contain UC-064 code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo(layer));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(status));
                Assert.That(entry.DefaultLocation, Is.EqualTo(location));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_OrchardLayoutEvolutionStep1Codes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        (string Code, int ExpectedStatus)[] expectedDomainCodes =
        [
            (MemberOrchardErrors.BoundaryRequiredForRelocation.Code, 409),
            (ZoneErrors.AlreadyHasPlantingRows.Code, 409),
            (ZoneErrors.InsufficientAreaForAutoLayout.Code, 400),
            (ZoneErrors.VersionLayoutIncompatibleWithCurrentPolygon.Code, 409),
            (PlantPositionErrors.CannotDeleteWithActivePlant.Code, 409),
            (PlantPositionErrors.CannotClearRowWithActivePlants.Code, 409),
            (OrchardLayoutVersionErrors.NotFoundCode, 404),
            (OrchardLayoutVersionErrors.CannotDeleteSystemVersion.Code, 409),
            (OrchardLayoutVersionErrors.MaxManualVersionsExceeded.Code, 409),
            (OrchardLayoutVersionErrors.SourceZoneNotFoundInVersionCode, 404)
        ];

        string[] expectedValidationCodes =
        [
            OrchardValidationCodes.OrchardIdRequired,
            OrchardValidationCodes.TargetCenterRequired,
            OrchardValidationCodes.TargetCenterInvalidFormat,
            OrchardValidationCodes.TargetCenterLongitudeOutOfRange,
            OrchardValidationCodes.TargetCenterLatitudeOutOfRange,
            OrchardValidationCodes.BoundaryRowVersionRequired,
            OrchardValidationCodes.BoundaryRowVersionInvalidFormat,
            PlantingRowValidationCodes.DirectionModeRequired,
            PlantingRowValidationCodes.DirectionModeInvalidValue,
            PlantingRowValidationCodes.ReferenceEdgeIndexRequired,
            PlantingRowValidationCodes.ReferenceEdgeIndexOutOfRange,
            PlantingRowValidationCodes.BearingDegreesRequired,
            PlantingRowValidationCodes.BearingDegreesOutOfRange,
            PlantingRowValidationCodes.RowSizingModeRequired,
            PlantingRowValidationCodes.RowSizingModeInvalidValue,
            PlantingRowValidationCodes.RowCountRequired,
            PlantingRowValidationCodes.RowCountOutOfRange,
            PlantingRowValidationCodes.RowSpacingMetersRequired,
            PlantingRowValidationCodes.RowSpacingMetersOutOfRange,
            PlantingRowValidationCodes.PositionSizingModeRequired,
            PlantingRowValidationCodes.PositionSizingModeInvalidValue,
            PlantingRowValidationCodes.PositionsPerRowRequired,
            PlantingRowValidationCodes.PositionsPerRowOutOfRange,
            PlantingRowValidationCodes.PlantSpacingMetersRequired,
            PlantingRowValidationCodes.PlantSpacingMetersOutOfRange,
            PlantingRowValidationCodes.BoundaryMarginMetersOutOfRange,
            PlantingRowValidationCodes.RowNamePrefixTooLong,
            PlantingRowValidationCodes.RowNamePrefixInvalidUnicode,
            PlantingRowValidationCodes.ZoneRowVersionRequired,
            PlantingRowValidationCodes.ZoneRowVersionInvalidFormat,
            OrchardLayoutVersionValidationCodes.OrchardIdRequired,
            OrchardLayoutVersionValidationCodes.VersionIdRequired,
            OrchardLayoutVersionValidationCodes.SourceZoneIdRequired,
            OrchardLayoutVersionValidationCodes.VersionNameRequired,
            OrchardLayoutVersionValidationCodes.VersionNameTooLong,
            OrchardLayoutVersionValidationCodes.VersionNameInvalidUnicode,
            OrchardLayoutVersionValidationCodes.NotesTooLong,
            OrchardLayoutVersionValidationCodes.CropSeasonIdInvalidValue,
            OrchardLayoutVersionValidationCodes.SourceTypeInvalidValue
        ];

        Assert.Multiple(() =>
        {
            foreach (var (code, expectedStatus) in expectedDomainCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Missing Domain code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Domain"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(expectedStatus));
                Assert.That(entry.DefaultLocation, Is.EqualTo("errorCode"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }

            foreach (var code in expectedValidationCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Missing Application validation code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Application"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("validationErrorItem"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }

    [Test]
    public void ErrorCatalog_CooperativeVietGapProtocolGovernanceCodes_MustBeRegisteredWithExpectedMetadata()
    {
        var catalog = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();

        (string Code, int ExpectedStatus)[] expectedDomainCodes =
        [
            (VarietyLifecycleErrors.ProhibitedInputProductCode, 400),
            (VarietyLifecycleErrors.ApproverCredentialsRequiredCode, 400),
            (VarietyLifecycleErrors.ChangeSummaryRequiredCode, 400),
            (VarietyLifecycleErrors.DesignatedOrchardsRequiredCode, 400),
            (VarietyLifecycleErrors.InvalidExpectedDurationDaysCode, 400),
            (VarietyLifecycleErrors.InvalidToleranceDaysCode, 400),
            (VarietyLifecycleErrors.InvalidPreHarvestCutoffDaysCode, 400),
            (VarietyLifecycleErrors.AdoptionNotFoundCode, 404),
            (VarietyLifecycleErrors.AdoptionSupersededCode, 409),
            (VarietyLifecycleErrors.ExceptionAdjustmentNotFoundCode, 404),
            (VarietyLifecycleErrors.ExceptionAlreadyReviewedCode, 409),
            (CropSeasonErrors.ProtocolNotPublishedCode, 409),
            (CropSeasonErrors.ProtocolScopeExcludedCode, 409),
            (CropSeasonErrors.UnresolvedMandatoryObligationsCode, 409),
            (CropSeasonErrors.PendingExceptionAlreadyExistsCode, 409)
        ];

        string[] expectedValidationCodes =
        [
            VarietyLifecycleValidationCodes.DefaultInputProductIdInvalid,
            VarietyLifecycleValidationCodes.ProtocolCodeRequired,
            VarietyLifecycleValidationCodes.ProtocolCodeTooLong,
            VarietyLifecycleValidationCodes.ProtocolNameRequired,
            VarietyLifecycleValidationCodes.ProtocolNameTooLong,
            VarietyLifecycleValidationCodes.StandardCodeRequired,
            VarietyLifecycleValidationCodes.StandardCodeTooLong,
            VarietyLifecycleValidationCodes.StandardVersionRequired,
            VarietyLifecycleValidationCodes.StandardVersionTooLong,
            VarietyLifecycleValidationCodes.TechnicalReferenceTooLong,
            VarietyLifecycleValidationCodes.ScopeTypeInvalid,
            VarietyLifecycleValidationCodes.DesignatedOrchardsRequired,
            VarietyLifecycleValidationCodes.DesignatedOrchardsInvalidId,
            VarietyLifecycleValidationCodes.ApproverTechnicalTitleRequired,
            VarietyLifecycleValidationCodes.ApproverTechnicalTitleTooLong,
            VarietyLifecycleValidationCodes.ApproverCredentialRefRequired,
            VarietyLifecycleValidationCodes.ApproverCredentialRefTooLong,
            VarietyLifecycleValidationCodes.ChangeSummaryRequired,
            VarietyLifecycleValidationCodes.ChangeSummaryTooLong,
            VarietyLifecycleValidationCodes.StageDescriptionTooLong,
            VarietyLifecycleValidationCodes.VietGapClauseRefTooLong,
            VarietyLifecycleValidationCodes.ExpectedDurationDaysInvalid,
            VarietyLifecycleValidationCodes.TransitionCriteriaTooLong,
            VarietyLifecycleValidationCodes.EnforcementLevelInvalid,
            VarietyLifecycleValidationCodes.AllowedToleranceDaysInvalid,
            VarietyLifecycleValidationCodes.VietGapCriterionCodeTooLong,
            VarietyLifecycleValidationCodes.RecommendedDosageTooLong,
            VarietyLifecycleValidationCodes.PreHarvestCutoffDaysInvalid,
            VarietyLifecycleValidationCodes.ExceptionDecisionRequired,
            VarietyLifecycleValidationCodes.ExceptionDecisionInvalid,
            VarietyLifecycleValidationCodes.ReviewDecisionNoteRequired,
            VarietyLifecycleValidationCodes.ReviewDecisionNoteTooLong,
            VarietyLifecycleValidationCodes.ReviewerCredentialRefRequired,
            VarietyLifecycleValidationCodes.ReviewerCredentialRefTooLong,
            VarietyLifecycleValidationCodes.AdoptionOrchardIdInvalid,
            InputProductValidationCodes.RegistrationCodeTooLong,
            InputProductValidationCodes.VietGapPermittedStatusInvalidValue,
            InputProductValidationCodes.PreHarvestIntervalDaysNegative,
            InputProductValidationCodes.ReEntryIntervalHoursNegative,
            InputProductValidationCodes.UsageRestrictionNoteTooLong,
            ProtocolComplianceValidationCodes.OrchardIdRequired,
            ProtocolComplianceValidationCodes.SeasonStatusInvalidValue
        ];

        Assert.Multiple(() =>
        {
            foreach (var (code, expectedStatus) in expectedDomainCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Missing Cooperative VietGAP Domain code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Domain"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(expectedStatus));
                Assert.That(entry.DefaultLocation, Is.EqualTo("errorCode"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }

            foreach (var code in expectedValidationCodes)
            {
                Assert.That(catalog.ContainsKey(code), Is.True, $"Missing Cooperative VietGAP validation code '{code}'.");
                var entry = catalog[code];
                Assert.That(entry.Layer, Is.EqualTo("Application"));
                Assert.That(entry.DefaultHttpStatus, Is.EqualTo(400));
                Assert.That(entry.DefaultLocation, Is.EqualTo("validationErrorItem"));
                Assert.That(entry.Description, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Conditions, Is.Not.Null.And.Not.Empty);
                Assert.That(entry.Distinctions, Is.Not.Null.And.Not.Empty);
            }
        });
    }
}
