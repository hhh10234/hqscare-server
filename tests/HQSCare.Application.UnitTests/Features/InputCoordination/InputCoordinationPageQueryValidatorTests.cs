using FluentValidation.Results;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputCoordination.Queries.GetCampaignDemandSummary;
using HQSCare.Application.Features.InputCoordination.Queries.GetCampaignItems;
using HQSCare.Application.Features.InputCoordination.Queries.GetInputAllocations;
using HQSCare.Application.Features.InputCoordination.Queries.GetInputCampaigns;
using HQSCare.Application.Features.InputCoordination.Queries.GetInputDemands;
using HQSCare.Application.Features.InputCoordination.Queries.GetInputHandoverLines;
using HQSCare.Application.Features.InputCoordination.Queries.GetInputHandovers;
using HQSCare.Application.Features.InputCoordination.Queries.GetMyInputDemands;
using HQSCare.Application.Features.InputCoordination.Queries.GetSupplierDeliveries;
using HQSCare.Application.Features.InputCoordination.Queries.GetSupplierDeliveryLines;
using HQSCare.Application.Features.InputCoordination.Validation;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InputCoordination;

[TestFixture]
public class InputCoordinationPageQueryValidatorTests
{
    private static IEnumerable<string> QueryNames =>
    [
        nameof(GetCampaignDemandSummaryQuery), nameof(GetCampaignItemsQuery),
        nameof(GetInputAllocationsQuery), nameof(GetInputCampaignsQuery),
        nameof(GetInputDemandsQuery), nameof(GetInputHandoverLinesQuery),
        nameof(GetInputHandoversQuery), nameof(GetMyInputDemandsQuery),
        nameof(GetSupplierDeliveriesQuery), nameof(GetSupplierDeliveryLinesQuery)
    ];

    [TestCaseSource(nameof(QueryNames))]
    public void Validate_DefaultPage_HasNoErrors(string queryName)
    {
        var result = Validate(queryName);

        Assert.That(result.IsValid, Is.True);
    }

    [TestCaseSource(nameof(QueryNames))]
    public void Validate_InvalidPageNumber_ReturnsCommonPageNumberOutOfRange(string queryName)
    {
        var result = Validate(queryName, pageNumber: 0);

        Assert.That(result.Errors, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(result.Errors[0].PropertyName, Is.EqualTo("PageNumber"));
            Assert.That(result.Errors[0].ErrorCode, Is.EqualTo(CommonValidationCodes.PageNumberOutOfRange));
        });
    }

    [TestCaseSource(nameof(QueryNames))]
    public void Validate_InvalidPageSize_ReturnsCommonPageSizeOutOfRange(string queryName)
    {
        var result = Validate(queryName, pageSize: 101);

        Assert.That(result.Errors, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(result.Errors[0].PropertyName, Is.EqualTo("PageSize"));
            Assert.That(result.Errors[0].ErrorCode, Is.EqualTo(CommonValidationCodes.PageSizeOutOfRange));
        });
    }

    [Test]
    public void Validate_CampaignFilterErrors_ReturnsExpectedCodes()
    {
        var validator = new GetInputCampaignsQueryValidator();

        var searchTooLong = validator.Validate(new GetInputCampaignsQuery(SearchTerm: new string('a', 101)));
        var badStatus = validator.Validate(new GetInputCampaignsQuery(Status: (InputCampaignStatus)999));
        var badMode = validator.Validate(new GetInputCampaignsQuery(Mode: (InputCampaignMode)999));

        Assert.Multiple(() =>
        {
            Assert.That(searchTooLong.Errors.Single().ErrorCode, Is.EqualTo(InputCoordinationValidationCodes.InputCampaignSearchTermTooLong));
            Assert.That(badStatus.Errors.Single().ErrorCode, Is.EqualTo(InputCoordinationValidationCodes.InputCampaignStatusInvalidValue));
            Assert.That(badMode.Errors.Single().ErrorCode, Is.EqualTo(InputCoordinationValidationCodes.InputCampaignModeInvalidValue));
        });
    }

    [Test]
    public void Validate_OptionalFilterIdentifiersAndHandoverStatus_ReturnsExpectedCodes()
    {
        var summaryEmptyItem = new GetCampaignDemandSummaryQueryValidator()
            .Validate(new GetCampaignDemandSummaryQuery(Guid.NewGuid(), CampaignItemId: Guid.Empty));
        var mineEmptyOrchard = new GetMyInputDemandsQueryValidator()
            .Validate(new GetMyInputDemandsQuery(Guid.NewGuid(), TargetOrchardId: Guid.Empty));
        var demandsEmptyItem = new GetInputDemandsQueryValidator()
            .Validate(new GetInputDemandsQuery(Guid.NewGuid(), CampaignItemId: Guid.Empty));
        var allocationsEmptyOrchard = new GetInputAllocationsQueryValidator()
            .Validate(new GetInputAllocationsQuery(Guid.NewGuid(), TargetOrchardId: Guid.Empty));
        var handoversEmptyCampaign = new GetInputHandoversQueryValidator()
            .Validate(new GetInputHandoversQuery(CampaignId: Guid.Empty));
        var handoversBadStatus = new GetInputHandoversQueryValidator()
            .Validate(new GetInputHandoversQuery(HandoverStatus: (HandoverStatus)999));

        Assert.Multiple(() =>
        {
            Assert.That(summaryEmptyItem.Errors.Single().ErrorCode, Is.EqualTo(InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired));
            Assert.That(mineEmptyOrchard.Errors.Single().ErrorCode, Is.EqualTo(InputCoordinationValidationCodes.InputCampaignTargetOrchardIdRequired));
            Assert.That(demandsEmptyItem.Errors.Single().ErrorCode, Is.EqualTo(InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired));
            Assert.That(allocationsEmptyOrchard.Errors.Single().ErrorCode, Is.EqualTo(InputCoordinationValidationCodes.InputCampaignTargetOrchardIdRequired));
            Assert.That(handoversEmptyCampaign.Errors.Single().ErrorCode, Is.EqualTo(InputCoordinationValidationCodes.InputCampaignCampaignIdRequired));
            Assert.That(handoversBadStatus.Errors.Single().ErrorCode, Is.EqualTo(InputCoordinationValidationCodes.InputCampaignHandoverStatusInvalidValue));
        });
    }

    private static ValidationResult Validate(string queryName, int pageNumber = 1, int pageSize = 20)
    {
        var id = Guid.NewGuid();
        return queryName switch
        {
            nameof(GetCampaignDemandSummaryQuery) => new GetCampaignDemandSummaryQueryValidator()
                .Validate(new GetCampaignDemandSummaryQuery(id, pageNumber, pageSize)),
            nameof(GetCampaignItemsQuery) => new GetCampaignItemsQueryValidator()
                .Validate(new GetCampaignItemsQuery(id, pageNumber, pageSize)),
            nameof(GetInputAllocationsQuery) => new GetInputAllocationsQueryValidator()
                .Validate(new GetInputAllocationsQuery(id, pageNumber, pageSize)),
            nameof(GetInputCampaignsQuery) => new GetInputCampaignsQueryValidator()
                .Validate(new GetInputCampaignsQuery(pageNumber, pageSize)),
            nameof(GetInputDemandsQuery) => new GetInputDemandsQueryValidator()
                .Validate(new GetInputDemandsQuery(id, pageNumber, pageSize)),
            nameof(GetInputHandoverLinesQuery) => new GetInputHandoverLinesQueryValidator()
                .Validate(new GetInputHandoverLinesQuery(id, pageNumber, pageSize)),
            nameof(GetInputHandoversQuery) => new GetInputHandoversQueryValidator()
                .Validate(new GetInputHandoversQuery(pageNumber, pageSize)),
            nameof(GetMyInputDemandsQuery) => new GetMyInputDemandsQueryValidator()
                .Validate(new GetMyInputDemandsQuery(id, pageNumber, pageSize)),
            nameof(GetSupplierDeliveriesQuery) => new GetSupplierDeliveriesQueryValidator()
                .Validate(new GetSupplierDeliveriesQuery(id, pageNumber, pageSize)),
            nameof(GetSupplierDeliveryLinesQuery) => new GetSupplierDeliveryLinesQueryValidator()
                .Validate(new GetSupplierDeliveryLinesQuery(id, id, pageNumber, pageSize)),
            _ => throw new ArgumentOutOfRangeException(nameof(queryName), queryName, "Unknown query.")
        };
    }
}
