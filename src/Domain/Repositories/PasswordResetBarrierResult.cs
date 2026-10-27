namespace HQSCare.Domain.Repositories;

public sealed record PasswordResetBarrierResult(
    bool Success,
    string Reason,
    int? LatestCommittedGeneration = null)
{
    public static PasswordResetBarrierResult Succeeded() => new(true, "Success");

    public static PasswordResetBarrierResult StaleGeneration(int latestGen) => new(false, "StaleGeneration", latestGen);

    public static PasswordResetBarrierResult CoordinationNotFound() => new(false, "CoordinationNotFound");

    public static PasswordResetBarrierResult DeliveryNotFound() => new(false, "DeliveryNotFound");

    public static PasswordResetBarrierResult LeaseExpired() => new(false, "LeaseExpired");

    public static PasswordResetBarrierResult FencingLostLease() => new(false, "FencingLostLease");

    public static PasswordResetBarrierResult ActivationFailed(string reason) => new(false, reason);
}
