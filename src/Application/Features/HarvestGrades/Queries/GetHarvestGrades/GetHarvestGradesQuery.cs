using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.HarvestGrades.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.HarvestGrades.Queries.GetHarvestGrades;

public sealed record GetHarvestGradesQuery(
    Guid OrchardId,
    Guid VarietyId,
    HarvestGradeStatus? Status = null) : IQuery<Result<IReadOnlyList<HarvestGradeResponse>>>;
