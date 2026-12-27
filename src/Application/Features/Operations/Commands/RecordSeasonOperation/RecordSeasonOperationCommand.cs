using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Operations.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Operations.Commands.RecordSeasonOperation;

public sealed record RecordSeasonOperationCommand(Guid CropSeasonId, OperationInput Input) : ICommand<Result<OperationReceipt>>, IPublicationCommand;
