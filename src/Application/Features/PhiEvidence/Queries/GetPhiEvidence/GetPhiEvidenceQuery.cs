using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.PhiEvidence.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.PhiEvidence.Queries.GetPhiEvidence;

public sealed record GetPhiEvidenceQuery(Guid CropSeasonId, Guid EvidenceId) : IQuery<Result<PhiEvidenceDetailResponse>>;
