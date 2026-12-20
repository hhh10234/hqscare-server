using System.Text.Json;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.FruitTypes;
using HQSCare.Application.Features.FruitTypes.Contracts;
#if !NAME_KEY_DROP
using HQSCare.Application.Features.Varieties;
#endif
using HQSCare.Application.Features.Varieties.Commands.CreateVarietyByName;
#if NAME_KEY_DROP
using HQSCare.Application.UnitTests.Common;
#endif
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using NUnit.Framework;
using HQSCare.Application.Features.Varieties.Validation;

namespace HQSCare.Application.UnitTests.Features.Varieties;

[TestFixture]
public sealed class CreateVarietyByNameTests
{
#if !NAME_KEY_DROP
    [Test]
    public async Task Handle_WhenNameIsAvailable_StagesCodeAndAuditForRequestedParent()
    {
        var parent = NewParent();
        var otherParent = Guid.NewGuid();
        var codes = new LegacyCodes(otherParent);
        var history = new History();
        var actor = new Actor();
        var handler = new CreateVarietyByNameCommandHandler(codes, new Parents(parent), history, actor, TimeProvider.System);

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
#endif

#if NAME_KEY_DROP
    [Test]
    public async Task Handle_WhenLegacyAdapterIsAbsent_StagesVarietyAndCodeFreeAudit()
    {
        var parent = NewParent();
        var varieties = new VarietyRepository();
        var histories = new History();
        var actor = new Actor();
        var services = new TestServiceProvider()
            .Register<IVarietyRepository>(varieties)
            .Register<IFruitTypeQueries>(new Parents(parent))
            .Register<IChangeHistoryRepository>(histories)
            .Register<ICurrentUser>(actor)
            .Register(TimeProvider.System);
        var handler = TestHandlerFactory.Create<CreateVarietyByNameCommandHandler>(services);

        var result = await handler.Handle(new CreateVarietyByNameCommand(parent.Id, " Shared name ", " Description "),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(varieties.Added, Is.Not.Null);
        Assert.That(histories.Entry, Is.Not.Null);
        var variety = varieties.Added!;
        var history = histories.Entry!;
        using var snapshot = JsonDocument.Parse(history.NewValues!);
        var saved = snapshot.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Id, Is.EqualTo(variety.Id).And.Not.EqualTo(Guid.Empty));
            Assert.That(variety.FruitTypeId, Is.EqualTo(parent.Id));
            Assert.That(variety.Name, Is.EqualTo("Shared name"));
            Assert.That(variety.Description, Is.EqualTo("Description"));
            Assert.That(variety.Status, Is.EqualTo(MasterDataStatus.Active));
            Assert.That(history.EntityId, Is.EqualTo(variety.Id));
            Assert.That(history.EntityType, Is.EqualTo(nameof(Variety)));
            Assert.That(history.ChangedBy, Is.EqualTo(actor.Id));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.OldValues, Is.Null);
            Assert.That(saved.TryGetProperty("Code", out _), Is.False);
            Assert.That(saved.GetProperty("FruitTypeId").GetGuid(), Is.EqualTo(parent.Id));
            Assert.That(saved.GetProperty("Name").GetString(), Is.EqualTo(variety.Name));
        });
    }
#endif

    [TestCase(true, "Variety.NameAlreadyExists")]
    [TestCase(false, "FruitType.NotFound")]
    public async Task Handle_WhenParentMissingOrNameTaken_DoesNotStageVarietyOrAudit(bool parentExists, string errorCode)
    {
        var parent = NewParent();
        var history = new History();
#if NAME_KEY_DROP
        var varieties = new VarietyRepository(parent.Id);
        var handler = new CreateVarietyByNameCommandHandler(varieties, new Parents(parentExists ? parent : null), history,
            new Actor(), TimeProvider.System);
#else
        var codes = new LegacyCodes(parent.Id);
        var handler = new CreateVarietyByNameCommandHandler(codes, new Parents(parentExists ? parent : null), history,
            new Actor(), TimeProvider.System);
#endif

        var result = await handler.Handle(new CreateVarietyByNameCommand(parent.Id, " Shared name ", null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(errorCode));
            Assert.That(result.Error.Description, Does.Not.Contain("INTERNAL_CODE"));
#if NAME_KEY_DROP
            Assert.That(varieties.Added, Is.Null);
#else
            Assert.That(codes.Added, Is.Null);
#endif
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

    private static FruitTypeResponse NewParent() => new(Guid.NewGuid(), "Fruit", null, MasterDataStatus.Active, []);

    private sealed class Parents(FruitTypeResponse? parent) : IFruitTypeQueries
    {
        public Task<FruitTypeResponse?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(parent?.Id == id ? parent : null);

        public Task<PaginatedList<FruitTypeResponse>> GetPagedListAsync(int pageNumber, int pageSize, string? searchTerm,
            MasterDataStatus? status, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<PaginatedList<FruitTypeNameOptionResponse>> GetNameOptionsAsync(
            int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, CancellationToken ct) =>
            throw new NotSupportedException();
    }

#if NAME_KEY_DROP
    private sealed class VarietyRepository(Guid? existingParent = null) : IVarietyRepository
    {
        public Variety? Added { get; private set; }

        public Task<string?> FindConflictingNameAsync(Guid fruitTypeId, string name, Guid? excludedId,
            CancellationToken ct) => Task.FromResult<string?>(
                fruitTypeId == existingParent && name == "Shared name" ? name : null);

        public Task AddAsync(Variety variety, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Added = variety;
            return Task.CompletedTask;
        }

        public Task<Variety?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
#endif

#if !NAME_KEY_DROP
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
#endif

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
