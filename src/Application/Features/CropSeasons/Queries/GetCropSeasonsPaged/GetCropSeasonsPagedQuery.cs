using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;

public sealed record GetCropSeasonsPagedQuery(
    Guid? MemberOrchardId,
    Guid? ZoneId = null,
    Guid? VarietyId = null,
    string? Status = null,
    int PageNumber = 1,
    int PageSize = 10) : IQuery<Result<PaginatedList<CropSeasonSummaryResponse>>>, IPaginatedQuery;
