using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.OutputContracts.Commands.CreateOutputContract;

internal sealed class CreateOutputContractCommandHandler(IOutputContractRepository repository,
    IOutputContractQueries queries, IChangeHistoryRepository historyRepository, ICurrentUser currentUser,
    IClientIpProvider clientIpProvider, TimeProvider clock, IContractUploadClaims claims)
    : IRequestHandler<CreateOutputContractCommand, Result<OutputContractDetailResponse>>
{
    public async Task<Result<OutputContractDetailResponse>> Handle(CreateOutputContractCommand request, CancellationToken ct)
    {
        var references = await queries.GetReferencesAsync(request.Items.Select(i => i.FruitTypeId!.Value).Distinct().ToArray(),
            request.Items.Select(i => i.UnitId!.Value).Distinct().ToArray(),
            request.Items.Where(i => i.VarietyId.HasValue).Select(i => i.VarietyId!.Value).Distinct().ToArray(), ct);
        foreach (var item in request.Items)
        {
            if (!references.FruitIds.Contains(item.FruitTypeId!.Value))
            {
                return Result.Failure<OutputContractDetailResponse>(FruitTypeErrors.NotFound(item.FruitTypeId.Value));
            }
            if (!references.UnitIds.Contains(item.UnitId!.Value))
            {
                return Result.Failure<OutputContractDetailResponse>(UnitErrors.NotFound(item.UnitId.Value));
            }
            if (item.VarietyId.HasValue && (!references.VarietyFruitIds.TryGetValue(item.VarietyId.Value, out var fruitId) || fruitId != item.FruitTypeId))
            {
                return Result.Failure<OutputContractDetailResponse>(VarietyErrors.NotFound(item.VarietyId.Value));
            }
        }
        var result = OutputContract.Create(request.ContractCode, request.BuyerName, request.SigningDate!.Value,
            request.ExpiryDate!.Value, request.Notes);
        if (result.IsFailure)
        {
            return Result.Failure<OutputContractDetailResponse>(result.Error);
        }
        var contract = result.Value;
        foreach (var input in request.Items)
        {
            var added = contract.AddItem(input.FruitTypeId!.Value, input.UnitId!.Value, input.QualityCriteria,
                input.RequiredQuantity!.Value, input.AgreedUnitPrice!.Value, input.DeliveryDeadline!.Value, input.VarietyId, input.Grade);
            if (added.IsFailure)
            {
                return Result.Failure<OutputContractDetailResponse>(added.Error);
            }
        }
        var claimed = await claims.StageClaimsAsync(contract.Id, ContractDocumentPurpose.Commercial, request.CommercialUploadIds,
            request.UploadRowVersions, ct);
        if (claimed.IsFailure) { return Result.Failure<OutputContractDetailResponse>(claimed.Error); }
        await repository.AddAsync(contract, ct);
        var history = ChangeHistory.Create("OutputContract", contract.Id, "Create",
            "ContractCode,BuyerName,SigningDate,ExpiryDate,Items,Status,Notes", null,
            JsonSerializer.Serialize(new { contract.ContractCode, contract.BuyerName, contract.SigningDate, contract.ExpiryDate,
                contract.Status, contract.Notes, Items = contract.ContractItems.Select(i => new { i.Id, i.FruitTypeId, i.VarietyId,
                    i.UnitId, i.QualityCriteria, i.Grade, i.RequiredQuantity, i.AgreedUnitPrice, i.DeliveryDeadline }) }),
            null, currentUser.Id, ActorType.User, clock.GetUtcNow(), clientIp: clientIpProvider.ClientIp);
        await historyRepository.AddAsync(history, ct);
        return Result.Success(new OutputContractDetailResponse(() => Convert.ToBase64String(contract.RowVersion))
        {
            Id = contract.Id, ContractCode = contract.ContractCode, BuyerName = contract.BuyerName,
            SigningDate = contract.SigningDate, ExpiryDate = contract.ExpiryDate, Status = contract.Status, Notes = contract.Notes,
            Items = contract.ContractItems.Select(i => new OutputContractItemResponse(i.Id, i.FruitTypeId, i.VarietyId, i.UnitId,
                i.QualityCriteria, i.Grade, i.RequiredQuantity, i.AgreedUnitPrice, i.DeliveryDeadline, i.QuantityDeliveredToBuyer)).ToArray()
        });
    }
}
