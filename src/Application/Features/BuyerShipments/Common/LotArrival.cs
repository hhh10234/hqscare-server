using HQSCare.Application.Common.Time;

namespace HQSCare.Application.Features.BuyerShipments;

// UC-095: the first day a lot can have been at the cooperative. The owner may declare a later delivery date than the day the lot was
// weighed, and a weighing may be entered some days late, so the earlier of the two counts.
public static class LotArrival
{
    public static DateOnly On(DateOnly deliveryDate, DateTimeOffset? receivedAt) =>
        receivedAt?.ToVietnamDate() is { } received && received < deliveryDate ? received : deliveryDate;
}
