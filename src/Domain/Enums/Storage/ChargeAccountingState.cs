namespace HQSCare.Domain.Enums;

/// <summary>
/// Quota liability state associated with a photo upload reservation (SPEC §6).
/// </summary>
public enum ChargeAccountingState
{
    Outstanding = 0,
    Allocated = 1,
    Refunded = 2
}
