using FluentValidation.TestHelper;
using HQSCare.Application.Features.ProtocolCompliance.Queries.GetOrchardProtocolComplianceDetail;
using HQSCare.Application.Features.ProtocolCompliance.Queries.GetProtocolComplianceReport;
using HQSCare.Application.Features.ProtocolCompliance.Validation;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Dashboards;

[TestFixture]
public sealed class Fe07Report3ValidatorTests
{
    [Test]
    public void Report_EmptyLifecycleFilter_ReturnsCatalogValidationCode()
    {
        var validator = new GetProtocolComplianceReportQueryValidator();
        var result = validator.TestValidate(new GetProtocolComplianceReportQuery(VarietyLifecycleId: Guid.Empty));
        result.ShouldHaveValidationErrorFor(q => q.VarietyLifecycleId)
            .WithErrorCode(ProtocolComplianceValidationCodes.VarietyLifecycleIdInvalidValue);
    }

    [Test]
    public void Detail_EmptyVarietyAndLifecycleFilters_ReturnCatalogValidationCodes()
    {
        var validator = new GetOrchardProtocolComplianceDetailQueryValidator();
        var result = validator.TestValidate(new GetOrchardProtocolComplianceDetailQuery(
            Guid.NewGuid(), VarietyId: Guid.Empty, VarietyLifecycleId: Guid.Empty));
        result.ShouldHaveValidationErrorFor(q => q.VarietyId)
            .WithErrorCode(ProtocolComplianceValidationCodes.VarietyIdInvalidValue);
        result.ShouldHaveValidationErrorFor(q => q.VarietyLifecycleId)
            .WithErrorCode(ProtocolComplianceValidationCodes.VarietyLifecycleIdInvalidValue);
    }

    [Test]
    public void Filters_NullOrNonEmptyGuids_AreAccepted()
    {
        var report = new GetProtocolComplianceReportQueryValidator();
        report.TestValidate(new GetProtocolComplianceReportQuery()).ShouldNotHaveAnyValidationErrors();
        report.TestValidate(new GetProtocolComplianceReportQuery(VarietyId: Guid.NewGuid(), VarietyLifecycleId: Guid.NewGuid()))
            .ShouldNotHaveAnyValidationErrors();
        var detail = new GetOrchardProtocolComplianceDetailQueryValidator();
        detail.TestValidate(new GetOrchardProtocolComplianceDetailQuery(Guid.NewGuid())).ShouldNotHaveAnyValidationErrors();
        detail.TestValidate(new GetOrchardProtocolComplianceDetailQuery(Guid.NewGuid(),
            VarietyId: Guid.NewGuid(), VarietyLifecycleId: Guid.NewGuid())).ShouldNotHaveAnyValidationErrors();
    }
}
