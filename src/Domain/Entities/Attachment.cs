using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed class Attachment : BaseEntity
{
    private Attachment()
    {
    }

    private Attachment(
        Guid id,
        string entityType,
        Guid entityId,
        FileType fileType,
        DocumentKind documentKind,
        string fileUrl,
        string fileName,
        string contentType,
        long fileSize,
        Guid? uploadedBy,
        ActorType actorType,
        DateTimeOffset uploadedAt)
        : base(id)
    {
        EntityType = entityType.Trim();
        EntityId = entityId;
        FileType = fileType;
        DocumentKind = documentKind;
        FileUrl = fileUrl.Trim();
        FileName = fileName.Trim();
        ContentType = contentType.Trim();
        FileSize = fileSize;
        UploadedBy = uploadedBy;
        ActorType = actorType;
        UploadedAt = uploadedAt;
    }

    public const int MaxEntityTypeLength = 50;
    public const int MaxFileUrlLength = 500;
    public const int MaxFileNameLength = 255;
    public const int MaxContentTypeLength = 100;

    public string EntityType { get; private set; } = string.Empty;

    public Guid EntityId { get; private set; }

    public FileType FileType { get; private set; }

    public DocumentKind DocumentKind { get; private set; }

    public string FileUrl { get; private set; } = string.Empty;

    public string FileName { get; private set; } = string.Empty;

    public string ContentType { get; private set; } = string.Empty;

    public long FileSize { get; private set; }

    public Guid? UploadedBy { get; private set; }

    public ActorType ActorType { get; private set; } = ActorType.User;

    public DateTimeOffset UploadedAt { get; private set; }

    public User? Uploader { get; private set; }

    public static Attachment Create(
        string entityType,
        Guid entityId,
        FileType fileType,
        DocumentKind documentKind,
        string fileUrl,
        string fileName,
        string contentType,
        long fileSize,
        Guid? uploadedBy,
        ActorType actorType,
        DateTimeOffset uploadedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);

        if (entityId == Guid.Empty)
        {
            throw new ArgumentException("Entity identifier cannot be empty Guid.", nameof(entityId));
        }

        if (entityType.Trim().Length > MaxEntityTypeLength)
        {
            throw new ArgumentException($"Entity type cannot exceed {MaxEntityTypeLength} characters.", nameof(entityType));
        }

        if (fileUrl.Trim().Length > MaxFileUrlLength)
        {
            throw new ArgumentException($"File URL cannot exceed {MaxFileUrlLength} characters.", nameof(fileUrl));
        }

        if (fileName.Trim().Length > MaxFileNameLength)
        {
            throw new ArgumentException($"File name cannot exceed {MaxFileNameLength} characters.", nameof(fileName));
        }

        if (contentType.Trim().Length > MaxContentTypeLength)
        {
            throw new ArgumentException($"Content type cannot exceed {MaxContentTypeLength} characters.", nameof(contentType));
        }

        if (fileSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fileSize), "File size must be greater than zero.");
        }

        if (uploadedBy == Guid.Empty)
        {
            throw new ArgumentException("UploadedBy identifier cannot be empty Guid when provided.", nameof(uploadedBy));
        }

        return new Attachment(
            Guid.NewGuid(),
            entityType,
            entityId,
            fileType,
            documentKind,
            fileUrl,
            fileName,
            contentType,
            fileSize,
            uploadedBy,
            actorType,
            uploadedAt);
    }
}
