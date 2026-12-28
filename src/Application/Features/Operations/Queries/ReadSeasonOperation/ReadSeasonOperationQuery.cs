using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Operations.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Operations.Queries.ReadSeasonOperation;

public sealed record ReadSeasonOperationQuery(Guid CropSeasonId) : IQuery<Result<SeasonWorkspace>>;
