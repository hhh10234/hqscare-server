using HQSCare.Application.Features.OutputContracts.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetOutputContract;

public sealed record GetOutputContractQuery(Guid Id) : IRequest<Result<OutputContractDetailDto>>;
