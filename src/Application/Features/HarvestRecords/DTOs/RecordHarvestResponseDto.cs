namespace HQSCare.Application.Features.HarvestRecords.DTOs;

public sealed record RecordHarvestResponseDto(Guid Id, PhiAssessmentDto PhiAssessment)
{
    public bool HasPhiWarning => !PhiAssessment.PermitsDelivery;
    public string? PhiWarningDetails => PhiAssessmentPresentation.WarningDetails(PhiAssessment);
}
