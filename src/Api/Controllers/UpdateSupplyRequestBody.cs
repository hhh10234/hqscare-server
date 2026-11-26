using HQSCare.Application.Features.SupplyRequests.Commands.UpdateSupplyRequest;

namespace HQSCare.Api.Controllers;

public sealed record UpdateSupplyRequestBody(byte[] RowVersion, string? Notes, IReadOnlyList<UpdateSupplyRequestItem> Items);
