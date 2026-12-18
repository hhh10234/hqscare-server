using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Users.Queries.GetUserById;

public sealed record GetUserByIdQuery(Guid Id) : IQuery<Result<UserResponse>>;
