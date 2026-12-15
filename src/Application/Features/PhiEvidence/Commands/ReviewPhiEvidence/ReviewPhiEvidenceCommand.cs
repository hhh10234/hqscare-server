using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.PhiEvidence.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.PhiEvidence.Commands.ReviewPhiEvidence;

public sealed record ReviewPhiEvidenceCommand(
    Guid CropSeasonId,
    Guid EvidenceId,
    int Version,
    bool? Verified,
    string? Reason)
    : ICommand<Result<PhiEvidenceMutationResponse>>, IPublicationCommand;
