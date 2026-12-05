using HQSCare.Application.Features.SupplyRequests.Commands.ChangeSupplyRequest;

namespace HQSCare.Api.Controllers;

public sealed record ChangeSupplyRequestBody(byte[] RowVersion, string? Reason, IReadOnlyList<ChangeSupplyRequestItem> Items);
