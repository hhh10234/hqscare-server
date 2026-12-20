using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Queries.GetPlantingRows;

public sealed record GetPlantingRowsQuery(
    Guid OrchardId,
    Guid ZoneId,
    int PageNumber = 1,
    int PageSize = 10) : IQuery<Result<PaginatedList<PlantingRowResponse>>>, IPaginatedQuery;
