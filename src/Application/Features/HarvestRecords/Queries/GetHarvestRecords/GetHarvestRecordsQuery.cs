using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.HarvestRecords.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.HarvestRecords.Queries.GetHarvestRecords;

public sealed record GetHarvestRecordsQuery(
    Guid CropSeasonId,
    int PageNumber = 1,
    int PageSize = 20) : IQuery<Result<PaginatedList<HarvestRecordDto>>>;
