using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Messaging;

internal sealed class TypedResultFailureFactory<TValue> : IResultFailureFactory<Result<TValue>>
{
    public Result<TValue> Create(Error error) => Result.Failure<TValue>(error);
}
