using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.PhiEvidence.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.PhiEvidence.Commands.SubmitPhiEvidence;

public sealed record SubmitPhiEvidenceCommand(
    Guid CropSeasonId,
    PhiEvidenceKind Kind,
    Guid? DeliveryLotId,
    Guid? InputProductId,
    Guid? TaskResourceId,
    PhiEvidenceInput? Content)
    : ICommand<Result<PhiEvidenceMutationResponse>>, IPhiSeasonMutationCommand;
