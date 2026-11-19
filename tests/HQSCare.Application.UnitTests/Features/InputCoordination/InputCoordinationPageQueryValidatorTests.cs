using FluentValidation.Results;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputCoordination;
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
    public void Validate_NullPage_ReturnsPageRequired(string queryName)
    {
        var result = Validate(queryName, null!);

        Assert.That(result.Errors, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(result.Errors[0].PropertyName, Is.EqualTo("Page"));
            Assert.That(result.Errors[0].ErrorCode, Is.EqualTo(CommonValidationCodes.PageRequired));
        });
    }

    [TestCaseSource(nameof(QueryNames))]
    public void Validate_ValidPage_HasNoErrors(string queryName)
    {
        var result = Validate(queryName, new InputCoordinationPage());

        Assert.That(result.IsValid, Is.True);
    }

    [TestCaseSource(nameof(QueryNames))]
    public void Validate_InvalidPageNumber_PreservesChildFieldAndCode(string queryName)
    {
        var result = Validate(queryName, new InputCoordinationPage(PageNumber: 0));

        Assert.That(result.Errors, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(result.Errors[0].PropertyName, Is.EqualTo("PageNumber"));
            Assert.That(result.Errors[0].ErrorCode,
                Is.EqualTo(InputCoordinationValidationCodes.InputCampaignPageNumberOutOfRange));
        });
    }

    private static ValidationResult Validate(string queryName, InputCoordinationPage page)
    {
        var id = Guid.NewGuid();
        return queryName switch
        {
            nameof(GetCampaignDemandSummaryQuery) => new GetCampaignDemandSummaryQueryValidator()
                .Validate(new GetCampaignDemandSummaryQuery(id, page)),
            nameof(GetCampaignItemsQuery) => new GetCampaignItemsQueryValidator()
                .Validate(new GetCampaignItemsQuery(id, page)),
            nameof(GetInputAllocationsQuery) => new GetInputAllocationsQueryValidator()
                .Validate(new GetInputAllocationsQuery(id, page)),
            nameof(GetInputCampaignsQuery) => new GetInputCampaignsQueryValidator()
                .Validate(new GetInputCampaignsQuery(page)),
            nameof(GetInputDemandsQuery) => new GetInputDemandsQueryValidator()
                .Validate(new GetInputDemandsQuery(id, page)),
            nameof(GetInputHandoverLinesQuery) => new GetInputHandoverLinesQueryValidator()
                .Validate(new GetInputHandoverLinesQuery(id, page)),
            nameof(GetInputHandoversQuery) => new GetInputHandoversQueryValidator()
                .Validate(new GetInputHandoversQuery(page)),
            nameof(GetMyInputDemandsQuery) => new GetMyInputDemandsQueryValidator()
                .Validate(new GetMyInputDemandsQuery(id, page)),
            nameof(GetSupplierDeliveriesQuery) => new GetSupplierDeliveriesQueryValidator()
                .Validate(new GetSupplierDeliveriesQuery(id, page)),
            nameof(GetSupplierDeliveryLinesQuery) => new GetSupplierDeliveryLinesQueryValidator()
                .Validate(new GetSupplierDeliveryLinesQuery(id, id, page)),
            _ => throw new ArgumentOutOfRangeException(nameof(queryName), queryName, "Unknown query.")
        };
    }
}
