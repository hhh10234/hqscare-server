using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Common.Messaging;

public interface ICommand<TResponse> : IRequest<TResponse> where TResponse : Result;

public interface ICommand : ICommand<Result>;
