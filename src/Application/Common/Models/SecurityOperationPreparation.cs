namespace HQSCare.Application.Common.Models;

public sealed record SecurityOperationPreparation(SecurityOperationSnapshot Operation, bool IsReplay);
