using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.HarvestGrades.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.HarvestGrades.Queries.GetHarvestGrade;

public sealed record GetHarvestGradeQuery(
    Guid OrchardId,
    Guid VarietyId,
    Guid GradeId) : IQuery<Result<HarvestGradeResponse>>;
