using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Account.Queries.GetMyProfile;

public sealed record GetMyProfileQuery : IQuery<Result<UserProfileResponse>>;
