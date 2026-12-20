using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.HarvestRecords.Queries.GetHarvestRecord;

public sealed record GetHarvestRecordQuery(Guid CropSeasonId, Guid HarvestRecordId) : IQuery<Result<HarvestRecordResponse>>;
