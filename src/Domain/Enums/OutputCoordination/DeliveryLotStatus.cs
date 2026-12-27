namespace HQSCare.Domain.Enums;

public enum DeliveryLotStatus
{
    Delivered = 1,
    Inspected = 2,
    Cancelled = 3,
    // AMENDMENT-v0.7: weighed by the cooperative, awaiting inspection (GBR-136).
    Received = 4
}
