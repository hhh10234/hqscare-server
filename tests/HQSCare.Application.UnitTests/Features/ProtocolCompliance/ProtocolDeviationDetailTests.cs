using FluentValidation.TestHelper;
using HQSCare.Application.Features.ProtocolCompliance;
using HQSCare.Application.Features.ProtocolCompliance.Contracts;
using HQSCare.Application.Features.ProtocolCompliance.Queries.GetProtocolDeviationDetail;
using HQSCare.Application.Features.ProtocolCompliance.Validation;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.ProtocolCompliance;

[TestFixture]
public sealed class ProtocolDeviationDetailTests
{
    [Test]
    public void Validator_EmptyId_ReturnsCatalogCode()
    {
        var result = new GetProtocolDeviationDetailQueryValidator().TestValidate(new GetProtocolDeviationDetailQuery(Guid.Empty));
        result.ShouldHaveValidationErrorFor(x => x.AdjustmentId)
            .WithErrorCode(ProtocolComplianceValidationCodes.AdjustmentIdRequired);
    }

    [Test]
    public void Validator_ExactId_IsValid() =>
        new GetProtocolDeviationDetailQueryValidator().TestValidate(new GetProtocolDeviationDetailQuery(Guid.NewGuid()))
            .ShouldNotHaveAnyValidationErrors();

    [TestCase(true)]
    [TestCase(false)]
    public async Task Handler_ForwardsExactIdAndCancellation_ReturnsDetailOrNotFound(bool found)
    {
        var id = Guid.NewGuid();
        var detail = new ProtocolDeviationSummaryItemResponse(id, Guid.NewGuid(), "Season", Guid.NewGuid(), "Orchard",
            "Owner", Guid.NewGuid(), "Care", CareEnforcementLevel.Recommended, "{}", "Original", "Adjusted", "Reason",
            new DateOnly(2026, 12, 20), CarePlanDeviationClassification.MinorDeviation,
            CarePlanAdjustmentApprovalStatus.AutoApproved, CarePlanAdjustmentStatus.Pending, null, null, null);
        var queries = new FakeQueries(found ? detail : null);
        using var cancellation = new CancellationTokenSource();
        var result = await new GetProtocolDeviationDetailQueryHandler(queries)
            .Handle(new GetProtocolDeviationDetailQuery(id), cancellation.Token);
        Assert.Multiple(() =>
        {
            Assert.That(queries.RequestedId, Is.EqualTo(id));
            Assert.That(queries.Token, Is.EqualTo(cancellation.Token));
            Assert.That(result.IsSuccess, Is.EqualTo(found));
        });
        if (found)
        {
            Assert.That(result.Value, Is.SameAs(detail));
        }
        else
        {
            Assert.That(result.Error, Is.EqualTo(CarePlanAdjustmentErrors.NotFound(id)));
        }
    }

    private sealed class FakeQueries(ProtocolDeviationSummaryItemResponse? response) : IProtocolComplianceQueries
    {
        internal Guid RequestedId { get; private set; }
        internal CancellationToken Token { get; private set; }

        public Task<ProtocolDeviationSummaryItemResponse?> GetDeviationDetailAsync(Guid adjustmentId, CancellationToken cancellationToken = default)
        {
            RequestedId = adjustmentId;
            Token = cancellationToken;
            return Task.FromResult(response);
        }

        public Task<ProtocolComplianceReportResponse> GetComplianceReportAsync(DateOnly asOfDate, DateOnly periodStart,
            DateOnly periodEnd, int lookaheadDays, Guid? varietyId, Guid? memberOrchardId, CropSeasonStatus? seasonStatus,
            Guid? varietyLifecycleId = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<OrchardProtocolComplianceDetailResponse?> GetOrchardComplianceDetailAsync(Guid memberOrchardId,
            DateOnly asOfDate, DateOnly periodStart, DateOnly periodEnd, int lookaheadDays, CropSeasonStatus? seasonStatus,
            Guid? varietyId = null, Guid? varietyLifecycleId = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
