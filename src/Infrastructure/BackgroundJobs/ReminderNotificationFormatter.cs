using System.Globalization;
using HQSCare.Domain.Entities;

namespace HQSCare.Infrastructure.BackgroundJobs;

public static class ReminderNotificationFormatter
{
    public const string CareDueEventType = "CareDueReminder";
    public const string StageReviewEventType = "StageReviewReminder";
    public const string CareDueDeduplicationPrefix = "JOB02:CareDue";
    public const string StageReviewDeduplicationPrefix = "JOB03:StageReview";

    public static string BuildCareDueDeduplicationKey(Guid expectedCareId, DateOnly expectedDate)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{CareDueDeduplicationPrefix}:{expectedCareId:N}:{expectedDate:yyyy-MM-dd}");
    }

    public static string BuildStageReviewDeduplicationKey(Guid cropSeasonStageId, DateOnly effectiveReviewDate)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{StageReviewDeduplicationPrefix}:{cropSeasonStageId:N}:{effectiveReviewDate:yyyy-MM-dd}");
    }

    public static string FormatCareDueContent(
        string careType,
        string seasonName,
        string? zoneName,
        DateOnly expectedDate)
    {
        ArgumentNullException.ThrowIfNull(careType);
        ArgumentNullException.ThrowIfNull(seasonName);

        var formattedDate = expectedDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var normalizedCareType = careType.Trim();
        var normalizedSeason = seasonName.Trim();
        var zoneClause = string.IsNullOrWhiteSpace(zoneName)
            ? string.Empty
            : $" (vùng {zoneName.Trim()})";

        var message = string.Create(
            CultureInfo.InvariantCulture,
            $"Nhắc nhở chăm sóc: Công việc \"{normalizedCareType}\" trong mùa vụ \"{normalizedSeason}\"{zoneClause} dự kiến ngày {formattedDate}. Vui lòng kiểm tra vườn và tạo công việc nếu cần.");

        return TruncateToMaxLength(message);
    }

    public static string FormatStageReviewContent(
        string stageName,
        string seasonName,
        string? zoneName,
        DateOnly effectiveReviewDate)
    {
        ArgumentNullException.ThrowIfNull(stageName);
        ArgumentNullException.ThrowIfNull(seasonName);

        var formattedDate = effectiveReviewDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var normalizedStage = stageName.Trim();
        var normalizedSeason = seasonName.Trim();
        var zoneClause = string.IsNullOrWhiteSpace(zoneName)
            ? string.Empty
            : $" (vùng {zoneName.Trim()})";

        var message = string.Create(
            CultureInfo.InvariantCulture,
            $"Nhắc nhở rà soát giai đoạn: Giai đoạn \"{normalizedStage}\" của mùa vụ \"{normalizedSeason}\"{zoneClause} đến hạn rà soát ngày {formattedDate}. Vui lòng đánh giá và xác nhận chuyển hoặc giữ giai đoạn.");

        return TruncateToMaxLength(message);
    }

    private static string TruncateToMaxLength(string value)
    {
        if (value.Length <= Notification.MaxContentLength)
        {
            return value;
        }

        return value[..(Notification.MaxContentLength - 3)].TrimEnd() + "...";
    }
}
