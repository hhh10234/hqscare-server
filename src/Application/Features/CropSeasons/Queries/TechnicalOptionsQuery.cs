using FluentValidation;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.VarietyLifecycles.Queries.PreviewProtocol;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.CropSeasons;

public sealed record TechnicalOptionsQuery(Guid? OrchardId) : IRequest<Result<TechnicalOptions>>;
public sealed record TechnicalOptions(DateOnly Today, List<TechnicalOrchard> Orchards, List<PlantOption> Plants, List<PendingFeedback> Pending);

public sealed class TechnicalOptionsQueryValidator : AbstractValidator<TechnicalOptionsQuery>
{
    public TechnicalOptionsQueryValidator()
    {
        RuleFor(x => x.OrchardId).NotEqual(Guid.Empty).WithErrorCode(Validation.CropSeasonValidationCodes.MemberOrchardIdRequired);
    }
}

internal sealed class TechnicalOptionsQueryHandler(ICurrentUser actor, IProtocolImpactQueries impacts, TimeProvider clock)
    : IRequestHandler<TechnicalOptionsQuery, Result<TechnicalOptions>>
{
    public async Task<Result<TechnicalOptions>> Handle(TechnicalOptionsQuery request, CancellationToken ct)
    {
        if (!SeasonAuthority.CanManage(actor))
        {
            return Result.Failure<TechnicalOptions>(SeasonAuthority.Forbidden);
        }
        return Result.Success(new TechnicalOptions(clock.GetVietnamToday(), await impacts.OrchardsAsync(ct),
            request.OrchardId is Guid id ? await impacts.PlantsAsync(id, ct) : [], await impacts.PendingAsync(ct)));
    }
}
