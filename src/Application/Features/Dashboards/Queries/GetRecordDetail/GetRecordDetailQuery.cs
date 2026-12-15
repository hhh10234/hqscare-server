using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Dashboards.Queries.GetRecordDetail;

public sealed record GetRecordDetailQuery(string RecordType, Guid RecordId) : IQuery<Result<SafeRecordDetailResponse>>;
