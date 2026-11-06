using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.InputProducts.Commands.DeleteInputProduct;

// RowVersion is the base64 text from the query string because DELETE has no body (same contract as Orchards_DeleteZone).
public sealed record DeleteInputProductCommand(Guid Id, string RowVersion) : ICommand;
