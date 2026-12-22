using HQSCare.Application.Common.Interfaces;
using HQSCare.Infrastructure.Services;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Constants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class CampaignPublicationEmailDelivery(ApplicationDbContext context,
    ISmtpEmailSender sender, ILogger<CampaignPublicationEmailDelivery> logger) : ICampaignPublicationEmailDelivery
{
    public async Task DeliverAsync(Guid campaignId, CancellationToken ct)
    {
        var campaign = await context.InputCampaigns.AsNoTracking().Where(c => c.Id == campaignId)
            .Select(c => new { c.CampaignName, c.RegistrationDeadline }).SingleOrDefaultAsync(ct);
        if (campaign is null)
        {
            return;
        }

        const int batchSize = 100;
        for (var offset = 0; ; offset += batchSize)
        {
            var recipients = await context.Notifications.IgnoreQueryFilters().AsNoTracking()
                .Where(n => n.EventType == "InputCampaignPublished" && n.ReferenceRecordType == nameof(InputCampaign) &&
                    n.ReferenceRecordId == campaignId && n.User != null && n.User.IsActive && !n.User.IsDeleted && n.User.Role == Roles.OrchardOwner)
                .OrderBy(n => n.Id).Skip(offset).Take(batchSize).Select(n => n.User!.Email).ToListAsync(ct);
            foreach (var email in recipients)
            {
                try
                {
                    await sender.SendCampaignPublishedEmailAsync(email, campaign.CampaignName, campaign.RegistrationDeadline, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogWarning("Campaign email delivery failed for {CampaignId}. Failure type {FailureType}.", campaignId, ex.GetType().Name);
                }
            }
            if (recipients.Count < batchSize)
            {
                return;
            }
        }
    }
}
