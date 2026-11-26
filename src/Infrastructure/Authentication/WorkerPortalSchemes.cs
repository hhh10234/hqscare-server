namespace HQSCare.Infrastructure.Authentication;

/// <summary>
/// Dedicated authentication scheme names for anonymous-capable Worker Portal tokens.
/// Segregated from owner JwtBearer auth so owner and worker tokens cannot cross-authenticate.
/// </summary>
public static class WorkerPortalSchemes
{
    public const string WorkerJoin = "WorkerJoin";

    public const string WorkerRecovery = "WorkerRecovery";

    public const string WorkerTask = "WorkerTask";

    public const string PolicyRequireWorkerJoin = "WorkerPortal.RequireWorkerJoin";

    public const string PolicyRequireWorkerRecovery = "WorkerPortal.RequireWorkerRecovery";

    public const string PolicyRequireWorkerTask = "WorkerPortal.RequireWorkerTask";
}
