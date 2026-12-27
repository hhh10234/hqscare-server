namespace HQSCare.Domain.Enums;

// AMENDMENT-v0.9 §5 (GBR-151): Draft, Issued, then Confirmed or Disputed; only a confirmed statement is paid.
public enum SettlementStatementStatus
{
    Draft = 1,
    Issued = 2,
    Confirmed = 3,
    Disputed = 4,
    Paid = 5,
    Cancelled = 6
}
