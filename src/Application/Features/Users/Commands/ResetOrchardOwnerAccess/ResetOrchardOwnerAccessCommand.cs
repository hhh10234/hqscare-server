using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Users.Commands.ResetOrchardOwnerAccess;

public sealed record ResetOrchardOwnerAccessCommand(
    Guid TargetUserId,
    bool? IdentityVerified,
    string Reason,
    byte[] RowVersion) : ICommand<Result<ResetOrchardOwnerAccessResponseDto>>;
