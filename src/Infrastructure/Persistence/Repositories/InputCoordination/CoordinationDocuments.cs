using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class CoordinationDocuments(ApplicationDbContext context, ICurrentUser currentUser,
    IClientIpProvider clientIp, TimeProvider clock, IConfiguration configuration, IHostEnvironment environment)
    : ICoordinationDocuments
{
    private string? _pendingPath;

    public async Task<Result<PaginatedList<CoordinationDocumentResponse>>> ListAsync(string targetType, Guid targetId, int pageNumber, int pageSize, CancellationToken ct)
    {
        if (!await CanAccessAsync(targetType, targetId, false, ct))
        {
            return Result.Failure<PaginatedList<CoordinationDocumentResponse>>(CoordinationDocumentErrors.NotFound);
        }
        var query = context.Attachments.AsNoTracking().Where(a => a.EntityType == targetType && a.EntityId == targetId);
        var count = await query.CountAsync(ct);
        var documents = await query.OrderByDescending(a => a.UploadedAt).ThenBy(a => a.Id).Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .Select(a => new CoordinationDocumentResponse(a.Id, a.EntityType, a.EntityId, a.FileName, a.ContentType, a.FileSize)).ToListAsync(ct);
        return Result.Success(new PaginatedList<CoordinationDocumentResponse>(documents, count, pageNumber, pageSize));
    }

    public async Task<Result<CoordinationDocumentResponse>> UploadAsync(string targetType, Guid targetId, string fileName, byte[] content, CancellationToken ct)
    {
        if (!await CanAccessAsync(targetType, targetId, true, ct))
        {
            return Result.Failure<CoordinationDocumentResponse>(CoordinationDocumentErrors.NotFound);
        }
        var contentType = DetectContentType(fileName, content);
        if (contentType is null)
        {
            return Result.Failure<CoordinationDocumentResponse>(CoordinationDocumentErrors.InvalidFile);
        }
        var root = GetPrivateRoot();
        if (root is null)
        {
            return Result.Failure<CoordinationDocumentResponse>(CoordinationDocumentErrors.StorageNotConfigured);
        }

        Directory.CreateDirectory(root);
        var storageName = $"{Guid.NewGuid():N}{Path.GetExtension(fileName).ToLowerInvariant()}";
        var storagePath = Path.Combine(root, storageName);
        await using (var file = new FileStream(storagePath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
        {
            _pendingPath = storagePath;
            await file.WriteAsync(content, ct);
        }
        var now = clock.GetUtcNow();
        var attachment = Attachment.Create(targetType, targetId,
            contentType == "application/pdf" ? FileType.Document : FileType.Photo,
            targetType == nameof(InputHandover) ? DocumentKind.FinalDeliveryReceipt : DocumentKind.PurchaseDocument,
            storageName, fileName, contentType, content.LongLength, currentUser.Id, ActorType.User, now);
        await context.Attachments.AddAsync(attachment, ct);
        await context.ChangeHistories.AddAsync(ChangeHistory.Create(nameof(Attachment), attachment.Id, "Create",
            "EntityType,EntityId,FileName", null, null, "Coordination document uploaded.", currentUser.Id, ActorType.User, now, clientIp.ClientIp), ct);
        return Result.Success(new CoordinationDocumentResponse(attachment.Id, targetType, targetId, fileName, contentType, content.LongLength));
    }

    public async Task<Result<CoordinationDocumentDownloadResponse>> DownloadAsync(string targetType, Guid targetId, Guid id, CancellationToken ct)
    {
        if (!await CanAccessAsync(targetType, targetId, false, ct))
        {
            return Result.Failure<CoordinationDocumentDownloadResponse>(CoordinationDocumentErrors.NotFound);
        }
        var document = await context.Attachments.AsNoTracking().Where(a => a.Id == id && a.EntityType == targetType && a.EntityId == targetId)
            .Select(a => new { a.FileUrl, a.FileName, a.ContentType }).SingleOrDefaultAsync(ct);
        if (document is null || document.FileUrl != Path.GetFileName(document.FileUrl) || document.FileUrl.Contains('\\'))
        {
            return Result.Failure<CoordinationDocumentDownloadResponse>(CoordinationDocumentErrors.NotFound);
        }
        var root = GetPrivateRoot();
        if (root is null)
        {
            return Result.Failure<CoordinationDocumentDownloadResponse>(CoordinationDocumentErrors.StorageNotConfigured);
        }
        var path = Path.Combine(root, document.FileUrl);
        if (!File.Exists(path))
        {
            return Result.Failure<CoordinationDocumentDownloadResponse>(CoordinationDocumentErrors.NotFound);
        }
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
        return Result.Success(new CoordinationDocumentDownloadResponse(stream, document.FileName, document.ContentType));
    }

    public void CompleteUpload(bool committed)
    {
        var pending = _pendingPath;
        _pendingPath = null;
        if (!committed && pending is not null)
        {
            File.Delete(pending);
        }
    }

    private async Task<bool> CanAccessAsync(string type, Guid id, bool write, CancellationToken ct)
    {
        var representative = currentUser.IsInRole(Roles.CooperativeRepresentative);
        if (write && !representative)
        {
            return false;
        }
        return type switch
        {
            nameof(InputCampaign) => representative && await context.InputCampaigns.AsNoTracking()
                .AnyAsync(c => c.Id == id && c.Status == InputCampaignStatus.Purchased, ct),
            nameof(SupplierDelivery) => representative && await context.SupplierDeliveries.AsNoTracking().AnyAsync(d => d.Id == id, ct),
            nameof(InputHandover) => await context.InputHandovers.AsNoTracking().AnyAsync(h => h.Id == id &&
                (representative || (currentUser.IsInRole(Roles.OrchardOwner) && h.MemberOrchard!.OwnerId == currentUser.Id)), ct),
            _ => false
        };
    }

    private string? GetPrivateRoot()
    {
        var root = configuration["CoordinationDocuments:RootPath"];
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
        {
            return null;
        }
        root = Path.GetFullPath(root);
        var relative = Path.GetRelativePath(environment.ContentRootPath, root);
        return relative == "." || (!relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
            !Path.IsPathFullyQualified(relative)) ? null : root;
    }

    internal static string? DetectContentType(string fileName, byte[] content)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (extension == ".pdf" && content.AsSpan().StartsWith("%PDF-"u8))
        {
            return "application/pdf";
        }
        if (extension == ".png" && content.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
        {
            return "image/png";
        }
        if (extension is ".jpg" or ".jpeg" && content.Length >= 3 && content[0] == 255 && content[1] == 216 && content[2] == 255)
        {
            return "image/jpeg";
        }
        return null;
    }
}
