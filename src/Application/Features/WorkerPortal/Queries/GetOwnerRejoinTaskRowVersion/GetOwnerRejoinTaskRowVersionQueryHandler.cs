using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetOwnerRejoinTaskRowVersion;

internal sealed class GetOwnerRejoinTaskRowVersionQueryHandler(ICareTaskRepository careTaskRepository)
    : IRequestHandler<GetOwnerRejoinTaskRowVersionQuery, Result<string>>
{
    public async Task<Result<string>> Handle(
        GetOwnerRejoinTaskRowVersionQuery request,
        CancellationToken cancellationToken)
    {
        var task = await careTaskRepository.GetByIdAsync(request.TaskId, cancellationToken);
        return Result.Success(RowVersionHelper.ToBase64(task?.RowVersion));
    }
}
