using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InputCoordination;

public sealed record InputCoordinationPage(
    int PageNumber = 1, int PageSize = 20, string? SearchTerm = null,
    InputCampaignStatus? Status = null, InputCampaignMode? Mode = null,
    Guid? CampaignItemId = null, Guid? TargetOrchardId = null, Guid? CampaignId = null,
    HandoverStatus? HandoverStatus = null);
