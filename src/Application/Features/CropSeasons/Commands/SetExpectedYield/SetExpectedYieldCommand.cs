using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Commands.SetExpectedYield;

// FE-02 AMENDMENT-v0.9 §6 (GBR-153): records or clears the expected yield of an active season; used only for the supply capacity.
public sealed record SetExpectedYieldCommand(Guid Id, decimal? ExpectedYieldKg, DateOnly? HarvestFrom, DateOnly? HarvestTo, string? RowVersion)
    : ICommand<Result>;
