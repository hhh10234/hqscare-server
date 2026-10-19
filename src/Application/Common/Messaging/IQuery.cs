using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Common.Messaging;

public interface IQuery<TResponse> : IRequest<TResponse> where TResponse : Result;
