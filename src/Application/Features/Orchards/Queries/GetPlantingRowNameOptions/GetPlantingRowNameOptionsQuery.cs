using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Queries.GetPlantingRowNameOptions;

public sealed record GetPlantingRowNameOptionsQuery(Guid OrchardId, Guid ZoneId, string? SearchTerm, int PageNumber, int PageSize)
    : IQuery<Result<PaginatedList<PlantingRowNameOptionResponse>>>, IPaginatedQuery;
