using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Users.Queries.GetOrchardOwnerById;

public sealed record GetOrchardOwnerByIdQuery(Guid Id) : IQuery<Result<OrchardOwnerDto>>;
