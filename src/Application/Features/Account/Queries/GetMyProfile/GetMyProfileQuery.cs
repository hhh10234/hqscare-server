using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Account.Queries.GetMyProfile;

public sealed record GetMyProfileQuery : IQuery<Result<UserProfileDto>>;
