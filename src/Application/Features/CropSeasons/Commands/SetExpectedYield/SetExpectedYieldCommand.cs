using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CropSeasons.Commands.SetExpectedYield;

// FE-02 (GBR-153): records or clears the estimate of an active season; used only for the supply capacity.
public sealed record SetExpectedYieldCommand(Guid Id, YieldOutlook? Outlook, decimal? PreviousYieldKg, DateOnly? HarvestFrom, DateOnly? HarvestTo,
    string? RowVersion) : ICommand<Result>;
