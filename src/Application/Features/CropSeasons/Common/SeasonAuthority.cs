using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;

namespace HQSCare.Application.Features.CropSeasons;

public static class SeasonAuthority
{
    public static bool CanManage(ICurrentUser? actor) => actor?.IsInRole(Roles.CooperativeRepresentative) == true;

    public static Error Forbidden => Error.Forbidden("Auth.Forbidden", "Only the cooperative can manage technical season decisions.");
}
