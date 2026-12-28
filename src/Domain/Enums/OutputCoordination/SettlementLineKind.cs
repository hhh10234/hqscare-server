namespace HQSCare.Domain.Enums;

// AMENDMENT-v0.9 §5 (GBR-146, GBR-149): what the cooperative pays for, per delivery lot.
public enum SettlementLineKind
{
    Sale = 1,
    Substandard = 2,
    Unshipped = 3,
    SurplusReturned = 4
}
