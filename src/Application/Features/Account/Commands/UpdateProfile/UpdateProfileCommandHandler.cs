using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Account.Commands.UpdateProfile;

internal sealed class UpdateProfileCommandHandler(
    ICurrentUser currentUser,
    IUserRepository userRepository)
    : IRequestHandler<UpdateProfileCommand, Result>
{
    public async Task<Result> Handle(UpdateProfileCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.Id;
        var user = await userRepository.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return Result.Failure(UserErrors.NotFound(userId));
        }

        user.UpdateProfile(request.FullName, request.PhoneNumber);

        return Result.Success();
    }
}
