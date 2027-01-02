using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetYieldHistory;

public sealed record GetYieldHistoryQuery(Guid Id) : IQuery<Result<YieldHistoryResponse>>;
