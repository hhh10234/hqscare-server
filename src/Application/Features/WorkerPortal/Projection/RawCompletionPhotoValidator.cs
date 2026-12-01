using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.WorkerPortal.Projection;

public sealed record RawCompletionPhotoEntry(long PhotoOrdinal, Guid AttachmentId);

public static class RawCompletionPhotoValidator
{
    public static Result ValidateRawPhotoEntries(IEnumerable<RawCompletionPhotoEntry>? entries)
    {
        if (entries is null)
        {
            return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
        }

        var ordered = entries.OrderBy(e => e.PhotoOrdinal).ToList();
        var seenAttachmentIds = new HashSet<Guid>();

        for (var i = 0; i < ordered.Count; i++)
        {
            var entry = ordered[i];
            if (entry.PhotoOrdinal != i || entry.AttachmentId == Guid.Empty)
            {
                return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
            }

            if (!seenAttachmentIds.Add(entry.AttachmentId))
            {
                return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
            }
        }

        return Result.Success();
    }
}
