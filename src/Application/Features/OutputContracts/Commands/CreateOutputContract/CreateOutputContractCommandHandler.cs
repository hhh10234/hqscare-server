using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.OutputContracts.Common;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.OutputContracts.Validation;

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
        for (var index = 0; index < request.Items.Count; index++)
        {
            var item = request.Items[index];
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
            if (OutputContractItemRules.CheckUnitAndExpiry(index, item.UnitId.Value, item.DeliveryDeadline!.Value, request.ExpiryDate!.Value, references) is { } invalid)
            {
                return Result.Failure<OutputContractDetailResponse>(invalid);
            }
            if (OutputContractItemRules.CheckQuantity(index, item.UnitId.Value, item.RequiredQuantity!.Value, references) is { } invalidQuantity)
            {
                return Result.Failure<OutputContractDetailResponse>(invalidQuantity);
            }
        }
        var result = OutputContract.Create(request.ContractCode, request.BuyerName, request.SigningDate!.Value,
            request.ExpiryDate!.Value, request.Notes, penaltyTerms: request.PenaltyTerms);
        if (result.IsFailure)
        {
            return Result.Failure<OutputContractDetailResponse>(result.Error);
        }
        var contract = result.Value;
        foreach (var input in request.Items)
        {
            var added = contract.AddItem(input.FruitTypeId!.Value, input.UnitId!.Value, input.QualityCriteria,
                input.RequiredQuantity!.Value, input.AgreedUnitPrice!.Value, input.DeliveryDeadline!.Value, input.VarietyId,
                input.TolerancePercent);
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
            "ContractCode,BuyerName,SigningDate,ExpiryDate,Items,Status,Notes,PenaltyTerms", null,
            JsonSerializer.Serialize(new { contract.ContractCode, contract.BuyerName, contract.SigningDate, contract.ExpiryDate,
                contract.Status, contract.Notes, contract.PenaltyTerms, Items = contract.ContractItems.Select(i => new { i.Id, i.FruitTypeId, i.VarietyId,
                    i.UnitId, i.QualityCriteria, i.RequiredQuantity, i.AgreedUnitPrice, i.DeliveryDeadline, i.TolerancePercent }) }),
            null, currentUser.Id, ActorType.User, clock.GetUtcNow(), clientIp: clientIpProvider.ClientIp);
        await historyRepository.AddAsync(history, ct);
        return Result.Success(OutputContractClosure.ToDetail(contract, []));
    }
}
