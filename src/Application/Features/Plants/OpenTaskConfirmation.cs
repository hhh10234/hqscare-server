namespace HQSCare.Application.Features.Plants;

internal static class OpenTaskConfirmation
{
    // Each confirmed ID becomes a SQL parameter, so the cap keeps the open-task query well under SQL Server's 2,100 limit.
    public const int MaxConfirmedOpenTaskIds = 500;
}
