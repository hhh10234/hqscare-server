using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Users;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Account.Queries.GetMyProfile;

internal sealed class GetMyProfileQueryHandler(
    ICurrentUser currentUser,
    IUserQueries userQueries,
    IPasswordChangeGateService passwordChangeGateService)
    : IRequestHandler<GetMyProfileQuery, Result<UserProfileResponse>>
{
    public async Task<Result<UserProfileResponse>> Handle(GetMyProfileQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.Id;
        var profile = await userQueries.GetProfileAsync(userId, cancellationToken);
        if (profile is null)
        {
            return Result.Failure<UserProfileResponse>(UserErrors.NotFound(userId));
        }

        var mustChange = await passwordChangeGateService.MustChangePasswordAsync(userId, cancellationToken);

        return Result.Success(profile with
        {
            MustChangePassword = mustChange
        });
    }
}
