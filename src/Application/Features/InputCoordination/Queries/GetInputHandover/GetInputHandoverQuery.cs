using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputHandover;

public sealed record GetInputHandoverQuery(Guid Id) : IQuery<Result<InputHandoverResponse>>;
