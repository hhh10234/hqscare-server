using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.MemberOrchards.Queries.GetMemberOrchardById;

public sealed record GetMemberOrchardByIdQuery(Guid Id) : IQuery<Result<MemberOrchardDetailResponse>>;
