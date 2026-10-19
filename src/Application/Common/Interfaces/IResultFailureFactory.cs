using System.Diagnostics.CodeAnalysis;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Interfaces;

public interface IResultFailureFactory<TResponse> where TResponse : Result
{
    [SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "Standard Result pattern Error parameter")]
    TResponse Create(Error error);
}
