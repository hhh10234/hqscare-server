using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OutputContracts.Commands.RemoveContractDocument;

// UC-088 step 4.1, GBR-156: takes out a wrongly uploaded document with a reason and optionally puts the right file in its place.
public sealed record RemoveContractDocumentCommand(Guid OutputContractId, Guid AttachmentId, string? Reason, Guid? ReplacementUploadId,
    string? ReplacementUploadRowVersion) : ICommand<Result>, IContractMutationCommand;
