using System.Text.Json;
using HQSCare.Application.Features.HarvestGrades.Commands.DeleteHarvestGrade;
using HQSCare.Application.Features.HarvestGrades.Commands.RetireHarvestGrade;
using HQSCare.Application.Features.Varieties.DTOs;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Application.UnitTests.Features.VarietyLifecycles;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.HarvestGrades;

[TestFixture]
public class RetireDeleteHarvestGradeCommandHandlerTests
{
    private static readonly DateTimeOffset FixedClockNow = new(2026, 11, 24, 3, 0, 0, TimeSpan.Zero);

    private Guid _owner;
    private MemberOrchard _orchard = null!;
    private Guid _varietyId;
    private FakeMemberOrchardRepository _orchardRepository = null!;
    private FakeVarietyQueries _varietyQueries = null!;
    private FakeHarvestGradeRepository _gradeRepository = null!;
    private FakeChangeHistoryRepository _historyRepository = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeClientIpProvider _clientIpProvider = null!;
    private FakeTimeProvider _clock = null!;

    private RetireHarvestGradeCommandHandler _retireHandler = null!;
    private DeleteHarvestGradeCommandHandler _deleteHandler = null!;

    [SetUp]
    public void SetUp()
    {
        _owner = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_owner);
        _clientIpProvider = new FakeClientIpProvider("192.168.1.100");
        _clock = new FakeTimeProvider(FixedClockNow);

        _orchardRepository = new FakeMemberOrchardRepository();
        _orchard = MemberOrchard.Create("VO-HG-01", "Main Orchard", "Ben Tre", ownerId: _owner);
        _orchardRepository.Orchards.Add(_orchard);

        _varietyId = Guid.NewGuid();
        _varietyQueries = new FakeVarietyQueries();
        _varietyQueries.Varieties[_varietyId] = new VarietyDto(
            _varietyId,
            Guid.NewGuid(),
            "Mango",
            "CAT",
            "Cat Hoa Loc",
            null,
            MasterDataStatus.Active,
            []);

        _gradeRepository = new FakeHarvestGradeRepository();
        _historyRepository = new FakeChangeHistoryRepository();

        _retireHandler = new RetireHarvestGradeCommandHandler(
            _orchardRepository,
            _varietyQueries,
            _gradeRepository,
            _historyRepository,
            _currentUser,
            _clientIpProvider,
            _clock);

        _deleteHandler = new DeleteHarvestGradeCommandHandler(
            _orchardRepository,
            _varietyQueries,
            _gradeRepository,
            _historyRepository,
            _currentUser,
            _clientIpProvider,
            _clock);
    }

    private HarvestGrade CreateGrade(
        string name = "Grade A",
        int order = 1,
        string? description = "First grade",
        Guid? orchardId = null,
        Guid? varietyId = null)
    {
        var result = HarvestGrade.Create(orchardId ?? _orchard.Id, varietyId ?? _varietyId, name, order, description);
        Assert.That(result.IsSuccess, Is.True);
        _gradeRepository.Grades.Add(result.Value);
        return result.Value;
    }

    // EF sets RowVersion from the database; tests stand in for it.
    private static void SetRowVersion(HarvestGrade grade, byte[] rowVersion)
    {
        typeof(HarvestGrade).GetProperty(nameof(HarvestGrade.RowVersion))!.SetValue(grade, rowVersion);
    }

    [Test]
    public async Task Retire_ActiveGrade_RetiresAndAudits()
    {
        var grade = CreateGrade();
        var command = new RetireHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, grade.RowVersion);

        var result = await _retireHandler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(grade.Status, Is.EqualTo(HarvestGradeStatus.Retired));
            Assert.That(_historyRepository.Histories, Has.Count.EqualTo(1));
        });

        var history = _historyRepository.Histories[0];
        Assert.Multiple(() =>
        {
            Assert.That(history.EntityType, Is.EqualTo("HarvestGrade"));
            Assert.That(history.EntityId, Is.EqualTo(grade.Id));
            Assert.That(history.Action, Is.EqualTo("StatusChange"));
            Assert.That(history.ChangedFields, Is.EqualTo("Status"));
            Assert.That(history.Reason, Is.Null);
            Assert.That(history.ChangedBy, Is.EqualTo(_owner));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(_clock.GetUtcNow()));
            Assert.That(history.ClientIp, Is.EqualTo("192.168.1.100"));
        });

        using var oldDoc = JsonDocument.Parse(history.OldValues!);
        using var newDoc = JsonDocument.Parse(history.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(oldDoc.RootElement.GetProperty("Status").GetString(), Is.EqualTo("Active"));
            Assert.That(newDoc.RootElement.GetProperty("Status").GetString(), Is.EqualTo("Retired"));
        });
    }

    [Test]
    public async Task Retire_PassesClientRowVersionToRepository()
    {
        var grade = CreateGrade();
        byte[] expectedRowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
        SetRowVersion(grade, expectedRowVersion);
        var command = new RetireHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, expectedRowVersion);

        var result = await _retireHandler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_gradeRepository.LastOriginalRowVersion, Is.EqualTo(expectedRowVersion));
    }

    [Test]
    public async Task Retire_InactiveVariety_Succeeds()
    {
        var grade = CreateGrade();
        _varietyQueries.Varieties[_varietyId] = new VarietyDto(
            _varietyId,
            Guid.NewGuid(),
            "Mango",
            "CAT",
            "Cat Hoa Loc",
            null,
            MasterDataStatus.Inactive,
            []);
        var command = new RetireHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, grade.RowVersion);

        var result = await _retireHandler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(grade.Status, Is.EqualTo(HarvestGradeStatus.Retired));
    }

    [Test]
    public async Task Retire_AlreadyRetired_ReturnsAlreadyRetired()
    {
        var grade = CreateGrade();
        var retireResult = grade.Retire();
        Assert.That(retireResult.IsSuccess, Is.True);
        var command = new RetireHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, grade.RowVersion);

        var result = await _retireHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(HarvestGradeErrors.AlreadyRetired));
            Assert.That(_historyRepository.Histories, Is.Empty);
            Assert.That(grade.Status, Is.EqualTo(HarvestGradeStatus.Retired));
        });
    }

    [Test]
    public async Task Retire_OrchardMissing_ReturnsMemberOrchardNotFound()
    {
        var grade = CreateGrade();
        var missingOrchardId = Guid.NewGuid();
        var command = new RetireHarvestGradeCommand(missingOrchardId, _varietyId, grade.Id, grade.RowVersion);

        var result = await _retireHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(missingOrchardId)));
            Assert.That(_historyRepository.Histories, Is.Empty);
            Assert.That(grade.Status, Is.EqualTo(HarvestGradeStatus.Active));
        });
    }

    [Test]
    public async Task Retire_OrchardOfAnotherOwner_ReturnsMemberOrchardNotFound()
    {
        var foreignOwner = Guid.NewGuid();
        var foreignOrchard = MemberOrchard.Create("VO-HG-02", "Foreign Orchard", "Ben Tre", ownerId: foreignOwner);
        _orchardRepository.Orchards.Add(foreignOrchard);
        var grade = CreateGrade(orchardId: foreignOrchard.Id);
        var command = new RetireHarvestGradeCommand(foreignOrchard.Id, _varietyId, grade.Id, grade.RowVersion);

        var result = await _retireHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(foreignOrchard.Id)));
            Assert.That(_historyRepository.Histories, Is.Empty);
            Assert.That(grade.Status, Is.EqualTo(HarvestGradeStatus.Active));
        });
    }

    [Test]
    public async Task Retire_VarietyMissing_ReturnsVarietyNotFound()
    {
        var grade = CreateGrade();
        var missingVarietyId = Guid.NewGuid();
        var command = new RetireHarvestGradeCommand(_orchard.Id, missingVarietyId, grade.Id, grade.RowVersion);

        var result = await _retireHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(VarietyErrors.NotFound(missingVarietyId)));
            Assert.That(_historyRepository.Histories, Is.Empty);
            Assert.That(grade.Status, Is.EqualTo(HarvestGradeStatus.Active));
        });
    }

    [Test]
    public async Task Retire_GradeMissing_ReturnsHarvestGradeNotFound()
    {
        var missingGradeId = Guid.NewGuid();
        var command = new RetireHarvestGradeCommand(_orchard.Id, _varietyId, missingGradeId, []);

        var result = await _retireHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(HarvestGradeErrors.NotFound(missingGradeId)));
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Retire_GradeOfAnotherVariety_ReturnsHarvestGradeNotFound()
    {
        var otherVarietyId = Guid.NewGuid();
        var grade = CreateGrade(varietyId: otherVarietyId);
        var command = new RetireHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, grade.RowVersion);

        var result = await _retireHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(HarvestGradeErrors.NotFound(grade.Id)));
            Assert.That(_historyRepository.Histories, Is.Empty);
            Assert.That(grade.Status, Is.EqualTo(HarvestGradeStatus.Active));
        });
    }

    [Test]
    public async Task Retire_GradeOfAnotherOrchard_ReturnsHarvestGradeNotFound()
    {
        var otherOrchardId = Guid.NewGuid();
        var grade = CreateGrade(orchardId: otherOrchardId);
        var command = new RetireHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, grade.RowVersion);

        var result = await _retireHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(HarvestGradeErrors.NotFound(grade.Id)));
            Assert.That(_historyRepository.Histories, Is.Empty);
            Assert.That(grade.Status, Is.EqualTo(HarvestGradeStatus.Active));
        });
    }

    [Test]
    public async Task Retire_StaleRowVersion_ReturnsConcurrencyConflict()
    {
        var grade = CreateGrade();
        byte[] original = [1, 2, 3, 4, 5, 6, 7, 8];
        SetRowVersion(grade, original);
        byte[] stale = [9, 10, 11, 12, 13, 14, 15, 16];
        var command = new RetireHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, stale);

        var result = await _retireHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            Assert.That(_historyRepository.Histories, Is.Empty);
            Assert.That(grade.Status, Is.EqualTo(HarvestGradeStatus.Active));
        });
    }

    [Test]
    public async Task Delete_UnusedGrade_RemovesAndAudits()
    {
        var grade = CreateGrade();
        byte[] rowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
        SetRowVersion(grade, rowVersion);
        var command = new DeleteHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, Convert.ToBase64String(rowVersion));

        var result = await _deleteHandler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_gradeRepository.Removed, Does.Contain(grade));
            Assert.That(_historyRepository.Histories, Has.Count.EqualTo(1));
        });

        var history = _historyRepository.Histories[0];
        Assert.Multiple(() =>
        {
            Assert.That(history.EntityType, Is.EqualTo("HarvestGrade"));
            Assert.That(history.EntityId, Is.EqualTo(grade.Id));
            Assert.That(history.Action, Is.EqualTo("Delete"));
            Assert.That(history.ChangedFields, Is.Null);
            Assert.That(history.NewValues, Is.Null);
            Assert.That(history.Reason, Is.Null);
            Assert.That(history.ChangedBy, Is.EqualTo(_owner));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(_clock.GetUtcNow()));
            Assert.That(history.ClientIp, Is.EqualTo("192.168.1.100"));
        });

        using var doc = JsonDocument.Parse(history.OldValues!);
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("GradeName").GetString(), Is.EqualTo("Grade A"));
            Assert.That(root.GetProperty("GradeOrder").GetInt32(), Is.EqualTo(1));
            Assert.That(root.GetProperty("Description").GetString(), Is.EqualTo("First grade"));
            Assert.That(root.GetProperty("Status").GetString(), Is.EqualTo("Active"));
        });
    }

    [Test]
    public async Task Delete_RetiredUnusedGrade_Removes()
    {
        var grade = CreateGrade();
        var retireResult = grade.Retire();
        Assert.That(retireResult.IsSuccess, Is.True);
        byte[] rowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
        SetRowVersion(grade, rowVersion);
        var command = new DeleteHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, Convert.ToBase64String(rowVersion));

        var result = await _deleteHandler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_gradeRepository.Removed, Does.Contain(grade));
    }

    [Test]
    public async Task Delete_PassesDecodedRowVersionToRepository()
    {
        var grade = CreateGrade();
        byte[] rowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
        SetRowVersion(grade, rowVersion);
        var command = new DeleteHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, Convert.ToBase64String(rowVersion));

        var result = await _deleteHandler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_gradeRepository.LastOriginalRowVersion, Is.EqualTo(rowVersion));
    }

    [Test]
    public async Task Delete_UsedGrade_ReturnsCannotDeleteReferenced()
    {
        var grade = CreateGrade();
        byte[] rowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
        SetRowVersion(grade, rowVersion);
        _gradeRepository.UsedGradeIds.Add(grade.Id);
        var command = new DeleteHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, Convert.ToBase64String(rowVersion));

        var result = await _deleteHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(HarvestGradeErrors.CannotDeleteReferenced));
            Assert.That(_gradeRepository.Removed, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Delete_OrchardMissing_ReturnsMemberOrchardNotFound()
    {
        var grade = CreateGrade();
        byte[] rowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
        SetRowVersion(grade, rowVersion);
        var missingOrchardId = Guid.NewGuid();
        var command = new DeleteHarvestGradeCommand(missingOrchardId, _varietyId, grade.Id, Convert.ToBase64String(rowVersion));

        var result = await _deleteHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(missingOrchardId)));
            Assert.That(_gradeRepository.Removed, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Delete_OrchardOfAnotherOwner_ReturnsMemberOrchardNotFound()
    {
        var foreignOwner = Guid.NewGuid();
        var foreignOrchard = MemberOrchard.Create("VO-HG-02", "Foreign Orchard", "Ben Tre", ownerId: foreignOwner);
        _orchardRepository.Orchards.Add(foreignOrchard);
        var grade = CreateGrade(orchardId: foreignOrchard.Id);
        byte[] rowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
        SetRowVersion(grade, rowVersion);
        var command = new DeleteHarvestGradeCommand(foreignOrchard.Id, _varietyId, grade.Id, Convert.ToBase64String(rowVersion));

        var result = await _deleteHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(foreignOrchard.Id)));
            Assert.That(_gradeRepository.Removed, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Delete_VarietyMissing_ReturnsVarietyNotFound()
    {
        var grade = CreateGrade();
        byte[] rowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
        SetRowVersion(grade, rowVersion);
        var missingVarietyId = Guid.NewGuid();
        var command = new DeleteHarvestGradeCommand(_orchard.Id, missingVarietyId, grade.Id, Convert.ToBase64String(rowVersion));

        var result = await _deleteHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(VarietyErrors.NotFound(missingVarietyId)));
            Assert.That(_gradeRepository.Removed, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Delete_GradeMissing_ReturnsHarvestGradeNotFound()
    {
        var missingGradeId = Guid.NewGuid();
        byte[] rowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
        var command = new DeleteHarvestGradeCommand(_orchard.Id, _varietyId, missingGradeId, Convert.ToBase64String(rowVersion));

        var result = await _deleteHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(HarvestGradeErrors.NotFound(missingGradeId)));
            Assert.That(_gradeRepository.Removed, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Delete_GradeOfAnotherVariety_ReturnsHarvestGradeNotFound()
    {
        var otherVarietyId = Guid.NewGuid();
        var grade = CreateGrade(varietyId: otherVarietyId);
        byte[] rowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
        SetRowVersion(grade, rowVersion);
        var command = new DeleteHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, Convert.ToBase64String(rowVersion));

        var result = await _deleteHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(HarvestGradeErrors.NotFound(grade.Id)));
            Assert.That(_gradeRepository.Removed, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Delete_GradeOfAnotherOrchard_ReturnsHarvestGradeNotFound()
    {
        var otherOrchardId = Guid.NewGuid();
        var grade = CreateGrade(orchardId: otherOrchardId);
        byte[] rowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
        SetRowVersion(grade, rowVersion);
        var command = new DeleteHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, Convert.ToBase64String(rowVersion));

        var result = await _deleteHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(HarvestGradeErrors.NotFound(grade.Id)));
            Assert.That(_gradeRepository.Removed, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Delete_StaleRowVersion_ReturnsConcurrencyConflict()
    {
        var grade = CreateGrade();
        byte[] original = [1, 2, 3, 4, 5, 6, 7, 8];
        SetRowVersion(grade, original);
        byte[] stale = [9, 10, 11, 12, 13, 14, 15, 16];
        var command = new DeleteHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, Convert.ToBase64String(stale));

        var result = await _deleteHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            Assert.That(_gradeRepository.Removed, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }
}
