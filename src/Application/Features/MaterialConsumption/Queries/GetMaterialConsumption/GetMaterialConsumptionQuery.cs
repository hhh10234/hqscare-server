using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.MaterialConsumption.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.MaterialConsumption.Queries.GetMaterialConsumption;

public sealed record GetMaterialConsumptionQuery(
    Guid OrchardId,
    Guid? CropSeasonId = null,
    Guid? ZoneId = null,
    Guid? InventoryItemId = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int PageNumber = 1,
    int PageSize = 20) : IQuery<Result<MaterialConsumptionReportResponse>>, IPaginatedQuery;
