using System.Globalization;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.BuyerShipments.Common;

// MSG-124: a fixed English template (GBR-135); the web app shows it in Vietnamese.
internal static class BuyerReturnMessage
{
    public static string Create(string lotCode, decimal quantity, string unitCode, BuyerReturnReason reason) =>
        string.Create(CultureInfo.InvariantCulture, $"Part of delivery lot {lotCode} ({quantity:0.####} {unitCode}) was returned. Reason: {Name(reason)}.");

    private static string Name(BuyerReturnReason reason) => reason switch
    {
        BuyerReturnReason.Quality => "quality",
        BuyerReturnReason.PesticideResidue => "pesticide residue",
        BuyerReturnReason.WrongSpecification => "wrong specification",
        _ => "other"
    };
}
