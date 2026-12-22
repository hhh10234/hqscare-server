using FluentValidation.TestHelper;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Units.Commands.CreateUnitByName;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using NUnit.Framework;
using HQSCare.Application.Features.Units.Validation;

namespace HQSCare.Application.UnitTests.Features.Units;

[TestFixture]
public sealed class CreateUnitByNameTests
{
    [Test]
    public async Task Handle_WhenNameIsNew_StoresInternalCodeAndActorHistory()
    {
        var repository = new UnitRepository();
        var history = new HistoryRepository();
        var actor = new Actor();
        var handler = new CreateUnitByNameCommandHandler(repository, history, actor, TimeProvider.System);

        var result = await handler.Handle(new CreateUnitByNameCommand(" Túi ", " Description "), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(repository.Added?.Code, Does.Match("^UNIT_[0-9A-F]{32}$"));
            Assert.That(repository.Added?.Name, Is.EqualTo("Túi"));
            Assert.That(result.Value.Id, Is.EqualTo(repository.Added?.Id));
            Assert.That(history.Added?.EntityId, Is.EqualTo(repository.Added?.Id));
            Assert.That(history.Added?.ChangedBy, Is.EqualTo(actor.Id));
            Assert.That(history.Added?.ActorType, Is.EqualTo(ActorType.User));
        });
    }

    [Test]
    public async Task Handle_WhenNameExists_RejectsWithoutWritingOrRevealingCode()
    {
        var repository = new UnitRepository { NameMatch = Unit.Create("PRIVATE_CODE", "Túi", null) };
        var history = new HistoryRepository();
        var handler = new CreateUnitByNameCommandHandler(repository, history, new Actor(), TimeProvider.System);

        var result = await handler.Handle(new CreateUnitByNameCommand(" Túi ", null), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(UnitErrors.NameAlreadyExistsCode));
            Assert.That(result.Error.Description, Does.Not.Contain("PRIVATE_CODE"));
            Assert.That(repository.Added, Is.Null);
            Assert.That(history.Added, Is.Null);
        });
    }

    [TestCase("")]
    [TestCase("  ")]
    public void Validate_WhenNameIsBlank_ReportsOnlyName(string name)
    {
        new CreateUnitByNameCommandValidator().TestValidate(new CreateUnitByNameCommand(name, null))
            .ShouldHaveValidationErrorFor(x => x.Name).WithErrorCode(UnitValidationCodes.NameRequired).Only();
    }

    [Test]
    public void Validate_WhenTextExceedsLimits_ReportsEachField()
    {
        var result = new CreateUnitByNameCommandValidator().TestValidate(new CreateUnitByNameCommand(
            new string('n', Unit.MaxNameLength + 1), new string('d', Unit.MaxDescriptionLength + 1)));

        result.ShouldHaveValidationErrorFor(x => x.Name).WithErrorCode(UnitValidationCodes.NameTooLong);
        result.ShouldHaveValidationErrorFor(x => x.Description).WithErrorCode(UnitValidationCodes.DescriptionTooLong);
    }

    private sealed class UnitRepository : IUnitRepository
    {
        public Unit? NameMatch { get; init; }
        public Unit? Added { get; private set; }
        public Task<Unit?> GetByIdAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<Unit?> GetByCodeAsync(string code, CancellationToken ct) => Task.FromResult<Unit?>(null);
        public Task<Unit?> GetByNameAsync(string name, Guid? excludedId, CancellationToken ct) =>
            Task.FromResult(NameMatch is not null && NameMatch.Name == name ? NameMatch : null);
        public Task<Unit?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task AddAsync(Unit unit, CancellationToken ct)
        {
            Added = unit;
            return Task.CompletedTask;
        }
    }

    private sealed class HistoryRepository : IChangeHistoryRepository
    {
        public ChangeHistory? Added { get; private set; }
        public Task AddAsync(ChangeHistory history, CancellationToken ct)
        {
            Added = history;
            return Task.CompletedTask;
        }

        public Task AddRangeAsync(IEnumerable<ChangeHistory> histories, CancellationToken ct) =>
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
