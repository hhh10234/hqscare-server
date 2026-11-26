using HQSCare.Application.Features.SupplyRequests.Commands.CreateSupplyRequest;

namespace HQSCare.Api.Controllers;

public sealed record CreateSupplyRequestBody(string RequestCode, string? Notes, IReadOnlyList<CreateSupplyRequestItem> Items);
