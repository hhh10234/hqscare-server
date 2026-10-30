using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class Worker : BaseAuditableEntity
{
    private Worker()
    {
    }

    private Worker(
        Guid id,
        Guid memberOrchardId,
        string name,
        string phoneNumber,
        DateTimeOffset createdAt)
        : base(id)
    {
        MemberOrchardId = memberOrchardId;
        Name = name;
        PhoneNumber = phoneNumber;
        CreatedAt = createdAt;
    }

    public const int MaxNameLength = 100;
    public const int MaxPhoneNumberLength = 20;

    public Guid MemberOrchardId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string PhoneNumber { get; private set; } = string.Empty;

    public MemberOrchard? MemberOrchard { get; private set; }

    public static Result<Worker> Create(
        Guid memberOrchardId,
        string name,
        string phoneNumber,
        DateTimeOffset createdAt)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MaxNameLength)
        {
            return Result.Failure<Worker>(WorkerErrors.InvalidPhone);
        }

        if (string.IsNullOrWhiteSpace(phoneNumber) || phoneNumber.Trim().Length > MaxPhoneNumberLength)
        {
            return Result.Failure<Worker>(WorkerErrors.InvalidPhone);
        }

        return Result.Success(new Worker(
            Guid.NewGuid(),
            memberOrchardId,
            name.Trim(),
            phoneNumber.Trim(),
            createdAt));
    }

    public Result UpdateDetails(string name, string phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MaxNameLength)
        {
            return Result.Failure(WorkerErrors.InvalidPhone);
        }

        if (string.IsNullOrWhiteSpace(phoneNumber) || phoneNumber.Trim().Length > MaxPhoneNumberLength)
        {
            return Result.Failure(WorkerErrors.InvalidPhone);
        }

        Name = name.Trim();
        PhoneNumber = phoneNumber.Trim();

        return Result.Success();
    }
}
