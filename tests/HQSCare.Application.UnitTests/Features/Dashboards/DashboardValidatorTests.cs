using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Dashboards.Queries.GetCooperativeCoordinationIndicator;
using HQSCare.Application.Features.Dashboards.Queries.GetOrchardOperationalIndicator;
using HQSCare.Application.Features.Dashboards.Queries.GetRecordDetail;
using HQSCare.Application.Features.Dashboards.Validation;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Dashboards;

[TestFixture]
public class DashboardValidatorTests
{
    private GetOrchardOperationalIndicatorQueryValidator _orchardIndicatorValidator = null!;
    private GetCooperativeCoordinationIndicatorQueryValidator _cooperativeIndicatorValidator = null!;
    private GetRecordDetailQueryValidator _recordDetailValidator = null!;

    [SetUp]
    public void SetUp()
    {
        _orchardIndicatorValidator = new GetOrchardOperationalIndicatorQueryValidator();
        _cooperativeIndicatorValidator = new GetCooperativeCoordinationIndicatorQueryValidator();
        _recordDetailValidator = new GetRecordDetailQueryValidator();
    }

    [TestCase("invalid-indicator")]
    [TestCase("")]
    public void OrchardIndicator_InvalidIndicator_ShouldHaveValidationError(string indicator)
    {
        var query = new GetOrchardOperationalIndicatorQuery(indicator, 1, 20);
        var result = _orchardIndicatorValidator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.Indicator)
            .WithErrorCode(DashboardValidationCodes.IndicatorInvalid);
    }

    [TestCase(OrchardDashboardIndicators.TodayWork)]
    [TestCase(OrchardDashboardIndicators.UpcomingWork)]
    [TestCase(OrchardDashboardIndicators.OverdueWork)]
    [TestCase(OrchardDashboardIndicators.DueCare)]
    [TestCase(OrchardDashboardIndicators.OverdueCare)]
    [TestCase(OrchardDashboardIndicators.PendingVerification)]
    [TestCase(OrchardDashboardIndicators.UnresolvedFindings)]
    [TestCase(OrchardDashboardIndicators.InventoryShortages)]
    [TestCase(OrchardDashboardIndicators.ActiveSeasons)]
    public void OrchardIndicator_ValidIndicator_ShouldNotHaveIndicatorError(string indicator)
    {
        var query = new GetOrchardOperationalIndicatorQuery(indicator, 1, 20);
        var result = _orchardIndicatorValidator.TestValidate(query);

        result.ShouldNotHaveValidationErrorFor(x => x.Indicator);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void OrchardIndicator_InvalidPageNumber_ShouldHaveValidationError(int page)
    {
        var query = new GetOrchardOperationalIndicatorQuery(OrchardDashboardIndicators.DueCare, page, 20);
        var result = _orchardIndicatorValidator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [TestCase(0)]
    [TestCase(101)]
    public void OrchardIndicator_InvalidPageSize_ShouldHaveValidationError(int size)
    {
        var query = new GetOrchardOperationalIndicatorQuery(OrchardDashboardIndicators.DueCare, 1, size);
        var result = _orchardIndicatorValidator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }

    [TestCase("unknown-indicator")]
    public void CooperativeIndicator_InvalidIndicator_ShouldHaveValidationError(string indicator)
    {
        var query = new GetCooperativeCoordinationIndicatorQuery(indicator, 1, 20);
        var result = _cooperativeIndicatorValidator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.Indicator)
            .WithErrorCode(DashboardValidationCodes.IndicatorInvalid);
    }

    [TestCase(CooperativeDashboardIndicators.ActiveCampaigns)]
    [TestCase(CooperativeDashboardIndicators.OutputContracts)]
    [TestCase(CooperativeDashboardIndicators.ContractFulfillment)]
    [TestCase(CooperativeDashboardIndicators.OpenSupplementaryRequests)]
    [TestCase(CooperativeDashboardIndicators.PublishedSummaries)]
    [TestCase(CooperativeDashboardIndicators.UnpublishedOrchards)]
    public void CooperativeIndicator_ValidIndicator_ShouldNotHaveIndicatorError(string indicator)
    {
        var query = new GetCooperativeCoordinationIndicatorQuery(indicator, 1, 20);
        var result = _cooperativeIndicatorValidator.TestValidate(query);

        result.ShouldNotHaveValidationErrorFor(x => x.Indicator);
    }

    [Test]
    public void RecordDetail_EmptyId_ShouldHaveValidationError()
    {
        var query = new GetRecordDetailQuery("CareTask", Guid.Empty);
        var result = _recordDetailValidator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.RecordId)
            .WithErrorCode(DashboardValidationCodes.RecordIdRequired);
    }

    [TestCase("InvalidRecordType")]
    [TestCase("")]
    public void RecordDetail_InvalidType_ShouldHaveValidationError(string type)
    {
        var query = new GetRecordDetailQuery(type, Guid.NewGuid());
        var result = _recordDetailValidator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.RecordType)
            .WithErrorCode(DashboardValidationCodes.RecordTypeInvalid);
    }

    [TestCase("CareTask")]
    [TestCase("CropSeason")]
    [TestCase("Finding")]
    [TestCase("InventoryItem")]
    [TestCase("ExpectedCare")]
    [TestCase("InputCampaign")]
    [TestCase("OutputContract")]
    [TestCase("OutputCommitment")]
    [TestCase("SupplementaryRequest")]
    [TestCase("SeasonProductionSummary")]
    [TestCase("VarietyLifecycle")]
    [TestCase("ProtocolException")]
    [TestCase("ProtocolCareObligation")]
    public void RecordDetail_ValidWhitelistTypes_ShouldNotHaveValidationError(string type)
    {
        var query = new GetRecordDetailQuery(type, Guid.NewGuid());
        var result = _recordDetailValidator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }
}
