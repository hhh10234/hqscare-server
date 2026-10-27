using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.MemberOrchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.MemberOrchards.Queries.GetMemberOrchardById;

public sealed record GetMemberOrchardByIdQuery(Guid Id) : IQuery<Result<MemberOrchardDetailDto>>;
