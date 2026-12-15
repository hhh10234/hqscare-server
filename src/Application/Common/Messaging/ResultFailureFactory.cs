using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Messaging;

internal sealed class ResultFailureFactory : IResultFailureFactory<Result>
{
    public Result Create(Error error) => Result.Failure(error);
}
