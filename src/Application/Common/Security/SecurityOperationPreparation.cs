namespace HQSCare.Application.Common.Security;

public sealed record SecurityOperationPreparation(SecurityOperationSnapshot Operation, bool IsReplay);
