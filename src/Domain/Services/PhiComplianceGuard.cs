using System.Globalization;

namespace HQSCare.Domain.Services;

public sealed record VerifiedChemicalApplicationSnapshot(
    Guid CareTaskId,
    DateOnly VerifiedDateInVietnam,
    Guid InputProductId,
    string ProductName,
    string? RegistrationCode,
    int PreHarvestIntervalDays);

public sealed record PhiComplianceAssessment(
    bool HasWarning,
    string? WarningDetails);

public static class PhiComplianceGuard
{
    public const int MaxWarningDetailsLength = 500;

    public static PhiComplianceAssessment Evaluate(
        DateOnly harvestOrDeliveryDate,
        IEnumerable<VerifiedChemicalApplicationSnapshot> recentApplications)
    {
        ArgumentNullException.ThrowIfNull(recentApplications);

        var violations = new List<string>();
        foreach (var app in recentApplications)
        {
            if (app.PreHarvestIntervalDays <= 0 || app.VerifiedDateInVietnam > harvestOrDeliveryDate)
            {
                continue;
            }

            var safeDate = app.VerifiedDateInVietnam.AddDays(app.PreHarvestIntervalDays);
            if (safeDate > harvestOrDeliveryDate)
            {
                var remainingDays = safeDate.DayNumber - harvestOrDeliveryDate.DayNumber;
                var codePart = string.IsNullOrWhiteSpace(app.RegistrationCode) ? string.Empty : $" [{app.RegistrationCode}]";
                violations.Add(
                    $"{app.ProductName}{codePart} (applied {app.VerifiedDateInVietnam.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}, PHI {app.PreHarvestIntervalDays}d, safe from {safeDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}, {remainingDays}d short)");
            }
        }

        if (violations.Count == 0)
        {
            return new PhiComplianceAssessment(HasWarning: false, WarningDetails: null);
        }

        var message = $"PHI warning: {string.Join("; ", violations)}.";
        if (message.Length > MaxWarningDetailsLength)
        {
            message = string.Concat(message.AsSpan(0, MaxWarningDetailsLength - 3), "...");
        }

        return new PhiComplianceAssessment(HasWarning: true, WarningDetails: message);
    }
}
