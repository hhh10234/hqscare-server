using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Users.Queries.GetUserById;

public sealed record GetUserByIdQuery(Guid Id) : IQuery<Result<UserDto>>;
