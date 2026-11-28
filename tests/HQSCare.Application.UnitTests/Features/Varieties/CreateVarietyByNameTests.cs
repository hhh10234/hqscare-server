using System.Text.Json;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.FruitTypes;
using HQSCare.Application.Features.FruitTypes.DTOs;
using HQSCare.Application.Features.Varieties;
using HQSCare.Application.Features.Varieties.Commands.CreateVariety;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Varieties;

[TestFixture]
public sealed class CreateVarietyByNameTests
{
    [Test]
    public async Task Handle_WhenNameIsAvailable_StagesCodeAndAuditForRequestedParent()
    {
        var parent = NewParent();
        var otherParent = Guid.NewGuid();
        var codes = new LegacyCodes(otherParent);
        var history = new History();
        var actor = new Actor();
        var handler = new CreateVarietyCommandHandler(codes, new Parents(parent), history, actor, TimeProvider.System);

        var result = await handler.Handle(new CreateVarietyByNameCommand(parent.Id, " Shared name ", " Description "),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(history.Entry, Is.Not.Null);
        using var snapshot = JsonDocument.Parse(history.Entry!.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(codes.Added?.Id, Is.EqualTo(result.Value.Id));
            Assert.That(codes.Added?.FruitTypeId, Is.EqualTo(parent.Id));
            Assert.That(codes.Added?.Name, Is.EqualTo("Shared name"));
            Assert.That(codes.Added?.Description, Is.EqualTo("Description"));
            Assert.That(codes.Code, Does.Match("^VARIETY_[0-9A-F]{32}$"));
            Assert.That(codes.DiscloseCodeOnConflict, Is.False);
            Assert.That(history.Entry.EntityId, Is.EqualTo(result.Value.Id));
            Assert.That(history.Entry.ChangedBy, Is.EqualTo(actor.Id));
            Assert.That(history.Entry.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(snapshot.RootElement.GetProperty("Code").GetString(), Is.EqualTo(codes.Code));
        });
    }

    [TestCase(true, "Variety.NameAlreadyExists")]
    [TestCase(false, "FruitType.NotFound")]
    public async Task Handle_WhenParentMissingOrNameTaken_DoesNotStageVarietyOrAudit(bool parentExists, string errorCode)
    {
        var parent = NewParent();
        var codes = new LegacyCodes(parent.Id);
        var history = new History();
        var handler = new CreateVarietyCommandHandler(codes, new Parents(parentExists ? parent : null), history,
            new Actor(), TimeProvider.System);

        var result = await handler.Handle(new CreateVarietyByNameCommand(parent.Id, " Shared name ", null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(errorCode));
            Assert.That(result.Error.Description, Does.Not.Contain("INTERNAL_CODE"));
            Assert.That(codes.Added, Is.Null);
            Assert.That(history.Entry, Is.Null);
        });
    }

    [Test]
    public void Validate_WhenParentAndNameAreMissing_ReportsExistingFieldCodes()
    {
        var result = new CreateVarietyByNameCommandValidator()
            .TestValidate(new CreateVarietyByNameCommand(Guid.Empty, " ", null));

        result.ShouldHaveValidationErrorFor(x => x.FruitTypeId).WithErrorCode(VarietyValidationCodes.FruitTypeIdRequired);
        result.ShouldHaveValidationErrorFor(x => x.Name).WithErrorCode(VarietyValidationCodes.NameRequired);
        Assert.That(result.Errors, Has.Count.EqualTo(2));
    }

    private static FruitTypeDto NewParent() => new(Guid.NewGuid(), "FRUIT", "Fruit", null, MasterDataStatus.Active, []);

    private sealed class Parents(FruitTypeDto? parent) : IFruitTypeQueries
    {
        public Task<FruitTypeDto?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(parent?.Id == id ? parent : null);

        public Task<PaginatedList<FruitTypeDto>> GetPagedListAsync(int pageNumber, int pageSize, string? searchTerm,
            MasterDataStatus? status, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<PaginatedList<FruitTypeNameOptionDto>> GetNameOptionsAsync(
            int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class LegacyCodes(Guid existingParent) : IVarietyLegacyCodes
    {
        public Variety? Added { get; private set; }
        public string? Code { get; private set; }
        public bool? DiscloseCodeOnConflict { get; private set; }

        public Task<string?> FindNameByCodeAsync(Guid fruitTypeId, string code, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<VarietyNameMatch?> FindByNameAsync(Guid fruitTypeId, string name, Guid? excludedId,
            CancellationToken ct) => Task.FromResult<VarietyNameMatch?>(
                fruitTypeId == existingParent && name == "Shared name" ? new(name, "INTERNAL_CODE") : null);

        public Task AddAsync(Variety variety, string code, bool discloseCodeOnConflict, CancellationToken ct)
        {
            Added = variety;
            Code = code;
            DiscloseCodeOnConflict = discloseCodeOnConflict;
            return Task.CompletedTask;
        }
    }

    private sealed class History : IChangeHistoryRepository
    {
        public ChangeHistory? Entry { get; private set; }

        public Task AddAsync(ChangeHistory history, CancellationToken ct = default)
        {
            Entry = history;
            return Task.CompletedTask;
        }

        public Task AddRangeAsync(IEnumerable<ChangeHistory> histories, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    private sealed class Actor : ICurrentUser
    {
        public Guid Id { get; } = Guid.NewGuid();
        public Guid? IdOrNull => Id;
        public Guid SessionId { get; } = Guid.NewGuid();
        public bool IsInRole(string role) => false;
    }
}
