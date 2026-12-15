using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Users.Queries.GetOrchardOwnerById;

public sealed record GetOrchardOwnerByIdQuery(Guid Id) : IQuery<Result<OrchardOwnerResponse>>;
