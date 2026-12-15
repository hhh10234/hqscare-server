using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.PhiEvidence.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.PhiEvidence.Commands.CorrectPhiEvidence;

public sealed record CorrectPhiEvidenceCommand(
    Guid CropSeasonId,
    Guid EvidenceId,
    byte[]? RowVersion,
    PhiEvidenceInput? Content)
    : ICommand<Result<PhiEvidenceMutationResponse>>, IPhiSeasonMutationCommand;
