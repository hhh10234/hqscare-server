using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Dashboards.Common.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Dashboards.Common.Queries.GetRecordDetail;

public sealed record GetRecordDetailQuery(string RecordType, Guid RecordId) : IQuery<Result<SafeRecordDetailDto>>;
