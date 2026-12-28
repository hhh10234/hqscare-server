using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Settlements.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Services;

namespace HQSCare.Application.Features.Settlements;

// Facts read under the contract lock. HasLegacyBuyerQuantity: the contract ended before shipments were recorded (D10).
public sealed record SettlementContractFacts(string ContractCode, OutputContractStatus Status, bool HasPendingLots, bool HasLegacyBuyerQuantity,
    IReadOnlyList<SettlementOrchardFacts> Orchards);

public sealed record SettlementOrchardFacts(Guid OrchardId, IReadOnlyList<SettlementLot> Lots, IReadOnlyDictionary<Guid, decimal> PaidQuota,
    IReadOnlyList<InputAdvanceInput> InputAdvances);

public interface ISettlementContext
{
    Task<SettlementContractFacts?> GetFactsAsync(Guid contractId, CancellationToken ct);

    // Tracked, with lines and deductions, every status.
    Task<IReadOnlyList<SettlementStatement>> GetStatementsAsync(Guid contractId, CancellationToken ct);
    Task<SettlementStatement?> GetOwnAsync(Guid orchardId, Guid statementId, Guid ownerId, CancellationToken ct);
    Task AddAsync(SettlementStatement statement, CancellationToken ct);
    void Remove(SettlementStatement draft);

    // Tracked return lines of the orchard's lots in the contract: not settled yet (statementId null) or settled in a statement.
    Task<IReadOnlyList<BuyerReturnLine>> GetReturnLinesAsync(Guid contractId, Guid orchardId, Guid? statementId, CancellationToken ct);

    Task<IReadOnlyDictionary<Guid, CropSeason>> GetSeasonsByLotAsync(IReadOnlyList<Guid> lotIds, CancellationToken ct);
    Task AddRevenueAsync(IReadOnlyList<RevenueTransaction> transactions, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, Guid?>> GetOwnersAsync(IReadOnlyList<Guid> orchardIds, CancellationToken ct);
    Task<string> GetOrchardNameAsync(Guid orchardId, CancellationToken ct);

    Task<IReadOnlyList<SettlementStatementResponse>?> ListForContractAsync(Guid contractId, CancellationToken ct);
    Task<PaginatedList<OrchardSettlementStatementResponse>?> ListForOrchardAsync(Guid orchardId, Guid ownerId, int pageNumber, int pageSize,
        CancellationToken ct);
}
