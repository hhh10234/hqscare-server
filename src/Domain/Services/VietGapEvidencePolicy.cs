namespace HQSCare.Domain.Services;

public sealed record ProductionScope(Guid MemberId, Guid OrchardId, Guid ZoneId, Guid ProductId, Guid? FacilityId);

public sealed record CertificatePeriod(
    Guid CertificateId, ProductionScope Scope, DateOnly From, DateOnly Through,
    bool Suspended, string SourceReference);

public sealed record IssuerConfirmation(Guid CertificateId, Guid LotId, DateOnly DeliveryDate, string SourceReference);

public sealed record CertificateDecision(bool CoveredAtHarvest, bool CoveredAtDelivery, bool IssuerConfirmed)
{
    public bool MayClaim => CoveredAtHarvest && (CoveredAtDelivery || IssuerConfirmed);
}

public sealed record CriterionRequirement(
    string Version, string Code, DateOnly From, DateOnly? Through, string Clause, string SourceReference,
    bool Mandatory);

public sealed record CriterionEvidence(
    string Version, string Code, Guid ResponsibleId, string Method, string? Reference, string? NotApplicableReason);

public static class VietGapEvidencePolicy
{
    public static CertificateDecision Assess(
        ProductionScope scope, Guid lotId, DateOnly harvest, DateOnly delivery,
        IReadOnlyCollection<CertificatePeriod> periods, IssuerConfirmation? confirmation)
    {
        if (delivery < harvest || lotId == Guid.Empty || scope.OrchardId == Guid.Empty
            || scope.ZoneId == Guid.Empty || scope.MemberId == Guid.Empty || scope.ProductId == Guid.Empty
            || scope.FacilityId == Guid.Empty)
        {
            return new(false, false, false);
        }

        var relevant = periods.Where(p => p.Scope == scope).ToArray();
        bool Suspended(DateOnly day) => relevant.Any(p => p.Suspended && p.From <= day && day <= p.Through);
        var issued = relevant.Where(p => !p.Suspended && p.CertificateId != Guid.Empty
            && p.From <= p.Through && !string.IsNullOrWhiteSpace(p.SourceReference)).ToArray();
        var atHarvest = issued.Where(p => p.From <= harvest && harvest <= p.Through).ToArray();
        var atDelivery = atHarvest.Any(p => delivery <= p.Through);
        var confirmed = confirmation is not null && confirmation.LotId == lotId
            && confirmation.DeliveryDate == delivery && !string.IsNullOrWhiteSpace(confirmation.SourceReference)
            && atHarvest.Any(p => p.CertificateId == confirmation.CertificateId && p.Through < delivery);
        var blocked = Suspended(delivery);
        return new(atHarvest.Length > 0 && !Suspended(harvest), atDelivery && !blocked, confirmed && !blocked);
    }

    public static bool CanPublish(string version, DateOnly date,
        IReadOnlyCollection<CriterionRequirement> applicableCatalog,
        IReadOnlyCollection<CriterionEvidence> evidence)
    {
        if (string.IsNullOrWhiteSpace(version) || applicableCatalog.Count == 0)
        {
            return false;
        }

        var catalog = new Dictionary<string, CriterionRequirement>(StringComparer.Ordinal);
        foreach (var rule in applicableCatalog)
        {
            if (rule.Version != version || string.IsNullOrWhiteSpace(rule.SourceReference)
                || string.IsNullOrWhiteSpace(rule.Clause) || string.IsNullOrWhiteSpace(rule.Code)
                || rule.From > date || rule.Through < date || !catalog.TryAdd(rule.Code, rule))
            {
                return false;
            }
        }

        foreach (var item in evidence)
        {
            if (item.Version != version || string.IsNullOrWhiteSpace(item.Code) || !catalog.Remove(item.Code)
                || item.ResponsibleId == Guid.Empty || string.IsNullOrWhiteSpace(item.Method)
                || string.IsNullOrWhiteSpace(item.Reference) == string.IsNullOrWhiteSpace(item.NotApplicableReason))
            {
                return false;
            }
        }

        return !catalog.Values.Any(rule => rule.Mandatory);
    }
}
