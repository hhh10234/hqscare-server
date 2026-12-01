using System.Text.Json;
using HQSCare.Application.Features.HarvestGrades.Commands.CreateHarvestGrade;
using HQSCare.Application.Features.HarvestGrades.Commands.UpdateHarvestGrade;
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
public class CreateUpdateHarvestGradeCommandHandlerTests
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

    private CreateHarvestGradeCommandHandler _createHandler = null!;
    private UpdateHarvestGradeCommandHandler _updateHandler = null!;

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

        _createHandler = new CreateHarvestGradeCommandHandler(
            _orchardRepository,
            _varietyQueries,
            _gradeRepository,
            _historyRepository,
            _currentUser,
            _clientIpProvider,
            _clock);

        _updateHandler = new UpdateHarvestGradeCommandHandler(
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

    [Test]
    public async Task Create_ValidCommand_AddsGradeAndReturnsId()
    {
        var command = new CreateHarvestGradeCommand(_orchard.Id, _varietyId, "Grade A", 1, "First grade");

        var result = await _createHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_gradeRepository.Added, Has.Count.EqualTo(1));
            var grade = _gradeRepository.Added[0];
            Assert.That(result.Value.Id, Is.EqualTo(grade.Id));
            Assert.That(grade.MemberOrchardId, Is.EqualTo(_orchard.Id));
            Assert.That(grade.VarietyId, Is.EqualTo(_varietyId));
            Assert.That(grade.GradeName, Is.EqualTo("Grade A"));
            Assert.That(grade.GradeOrder, Is.EqualTo(1));
            Assert.That(grade.Description, Is.EqualTo("First grade"));
            Assert.That(grade.Status, Is.EqualTo(HarvestGradeStatus.Active));
        });
    }

    [Test]
    public async Task Create_Success_AuditUsesActorClockAndClientIp()
    {
        var command = new CreateHarvestGradeCommand(_orchard.Id, _varietyId, "Grade A", 1, "First grade");

        var result = await _createHandler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_historyRepository.Histories, Has.Count.EqualTo(1));

        var history = _historyRepository.Histories[0];
        Assert.Multiple(() =>
        {
            Assert.That(history.EntityType, Is.EqualTo("HarvestGrade"));
            Assert.That(history.EntityId, Is.EqualTo(result.Value.Id));
            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.ChangedFields, Is.EqualTo("GradeName,GradeOrder,Description,Status"));
            Assert.That(history.OldValues, Is.Null);
            Assert.That(history.Reason, Is.Null);
            Assert.That(history.ChangedBy, Is.EqualTo(_owner));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(_clock.GetUtcNow()));
            Assert.That(history.ClientIp, Is.EqualTo("192.168.1.100"));
        });

        using var doc = JsonDocument.Parse(history.NewValues!);
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("GradeName").GetString(), Is.EqualTo("Grade A"));
            Assert.That(root.GetProperty("GradeOrder").GetInt32(), Is.EqualTo(1));
            Assert.That(root.GetProperty("Description").GetString(), Is.EqualTo("First grade"));
            Assert.That(root.GetProperty("Status").GetString(), Is.EqualTo("Active"));
            Assert.That(root.TryGetProperty("ClientIp", out _), Is.False);
        });
    }

    [Test]
    public async Task Create_TrimsGradeNameBeforeDuplicateCheckAndCreate()
    {
        var command = new CreateHarvestGradeCommand(_orchard.Id, _varietyId, "  Grade A  ", 1, null);

        var result = await _createHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_gradeRepository.LastExistsByNameGradeName, Is.EqualTo("Grade A"));
            Assert.That(_gradeRepository.Added[0].GradeName, Is.EqualTo("Grade A"));
        });
    }

    [Test]
    public async Task Create_OrchardMissing_ReturnsMemberOrchardNotFound()
    {
        var missingOrchardId = Guid.NewGuid();
        var command = new CreateHarvestGradeCommand(missingOrchardId, _varietyId, "Grade A", 1, null);

        var result = await _createHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(missingOrchardId)));
            Assert.That(_gradeRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Create_OrchardOfAnotherOwner_ReturnsMemberOrchardNotFound()
    {
        var foreignOwner = Guid.NewGuid();
        var foreignOrchard = MemberOrchard.Create("VO-HG-02", "Foreign Orchard", "Tien Giang", ownerId: foreignOwner);
        _orchardRepository.Orchards.Add(foreignOrchard);

        var command = new CreateHarvestGradeCommand(foreignOrchard.Id, _varietyId, "Grade A", 1, null);

        var result = await _createHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(foreignOrchard.Id)));
            Assert.That(_gradeRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Create_VarietyMissing_ReturnsVarietyNotFound()
    {
        var missingVarietyId = Guid.NewGuid();
        var command = new CreateHarvestGradeCommand(_orchard.Id, missingVarietyId, "Grade A", 1, null);

        var result = await _createHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(VarietyErrors.NotFound(missingVarietyId)));
            Assert.That(_gradeRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Create_VarietyInactive_ReturnsVarietyInactive()
    {
        _varietyQueries.Varieties[_varietyId] = _varietyQueries.Varieties[_varietyId] with { Status = MasterDataStatus.Inactive };
        var command = new CreateHarvestGradeCommand(_orchard.Id, _varietyId, "Grade A", 1, null);

        var result = await _createHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(VarietyErrors.Inactive));
            Assert.That(_gradeRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Create_FiftyGradesExist_ReturnsLimitExceeded()
    {
        for (var i = 1; i <= 25; i++)
        {
            CreateGrade($"Active {i}", i);
        }

        for (var i = 26; i <= 50; i++)
        {
            var retired = CreateGrade($"Retired {i}", i);
            var retireResult = retired.Retire();
            Assert.That(retireResult.IsSuccess, Is.True);
        }

        var command = new CreateHarvestGradeCommand(_orchard.Id, _varietyId, "Grade 51", 51, null);

        var result = await _createHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(HarvestGradeErrors.LimitExceeded));
            Assert.That(_gradeRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Create_FortyNineGradesExist_Succeeds()
    {
        for (var i = 1; i <= 49; i++)
        {
            CreateGrade($"Grade {i}", i);
        }

        var command = new CreateHarvestGradeCommand(_orchard.Id, _varietyId, "Grade 50", 50, null);

        var result = await _createHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_gradeRepository.Added, Has.Count.EqualTo(1));
            Assert.That(_gradeRepository.Added[0].GradeName, Is.EqualTo("Grade 50"));
        });
    }

    [Test]
    public async Task Create_GradesOfOtherVarietyDoNotCountTowardsLimit()
    {
        var otherVarietyId = Guid.NewGuid();
        for (var i = 1; i <= 50; i++)
        {
            CreateGrade($"Other {i}", i, varietyId: otherVarietyId);
        }

        var command = new CreateHarvestGradeCommand(_orchard.Id, _varietyId, "First Grade My Variety", 1, null);

        var result = await _createHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_gradeRepository.Added, Has.Count.EqualTo(1));
            Assert.That(_gradeRepository.Added[0].GradeName, Is.EqualTo("First Grade My Variety"));
        });
    }

    [Test]
    public async Task Create_DuplicateNameOfRetiredGrade_ReturnsDuplicateName()
    {
        var existing = CreateGrade("Grade A", 1);
        var retireResult = existing.Retire();
        Assert.That(retireResult.IsSuccess, Is.True);

        var command = new CreateHarvestGradeCommand(_orchard.Id, _varietyId, "grade a", 2, null);

        var result = await _createHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(HarvestGradeErrors.DuplicateName));
            Assert.That(_gradeRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Update_ValidCommand_UpdatesGradeAndAudits()
    {
        var grade = CreateGrade("Grade A", 1, "Desc A");
        var command = new UpdateHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, "Grade B", 2, "Desc B", grade.RowVersion);

        var result = await _updateHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(grade.GradeName, Is.EqualTo("Grade B"));
            Assert.That(grade.GradeOrder, Is.EqualTo(2));
            Assert.That(grade.Description, Is.EqualTo("Desc B"));
            Assert.That(_historyRepository.Histories, Has.Count.EqualTo(1));
        });

        var history = _historyRepository.Histories[0];
        Assert.Multiple(() =>
        {
            Assert.That(history.EntityType, Is.EqualTo("HarvestGrade"));
            Assert.That(history.EntityId, Is.EqualTo(grade.Id));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo("GradeName,GradeOrder,Description,Status"));
            Assert.That(history.Reason, Is.Null);
            Assert.That(history.ChangedBy, Is.EqualTo(_owner));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(_clock.GetUtcNow()));
            Assert.That(history.ClientIp, Is.EqualTo("192.168.1.100"));
        });

        using var oldDoc = JsonDocument.Parse(history.OldValues!);
        var oldRoot = oldDoc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(oldRoot.GetProperty("GradeName").GetString(), Is.EqualTo("Grade A"));
            Assert.That(oldRoot.GetProperty("GradeOrder").GetInt32(), Is.EqualTo(1));
            Assert.That(oldRoot.GetProperty("Description").GetString(), Is.EqualTo("Desc A"));
            Assert.That(oldRoot.GetProperty("Status").GetString(), Is.EqualTo("Active"));
        });

        using var newDoc = JsonDocument.Parse(history.NewValues!);
        var newRoot = newDoc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(newRoot.GetProperty("GradeName").GetString(), Is.EqualTo("Grade B"));
            Assert.That(newRoot.GetProperty("GradeOrder").GetInt32(), Is.EqualTo(2));
            Assert.That(newRoot.GetProperty("Description").GetString(), Is.EqualTo("Desc B"));
            Assert.That(newRoot.GetProperty("Status").GetString(), Is.EqualTo("Active"));
        });
    }

    [Test]
    public async Task Update_PassesClientRowVersionToRepository()
    {
        var grade = CreateGrade();
        var clientRowVersion = grade.RowVersion;
        var command = new UpdateHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, "Grade A", 2, null, clientRowVersion);

        var result = await _updateHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_gradeRepository.LastOriginalRowVersion, Is.EqualTo(clientRowVersion));
        });
    }

    [Test]
    public async Task Update_RetiredGrade_UpdatesAndKeepsRetiredStatus()
    {
        var grade = CreateGrade("Grade A", 1);
        var retireResult = grade.Retire();
        Assert.That(retireResult.IsSuccess, Is.True);

        var command = new UpdateHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, "Grade A Renamed", 2, "New Desc", grade.RowVersion);

        var result = await _updateHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(grade.GradeName, Is.EqualTo("Grade A Renamed"));
            Assert.That(grade.GradeOrder, Is.EqualTo(2));
            Assert.That(grade.Description, Is.EqualTo("New Desc"));
            Assert.That(grade.Status, Is.EqualTo(HarvestGradeStatus.Retired));
        });
    }

    [Test]
    public async Task Update_InactiveVariety_Succeeds()
    {
        var grade = CreateGrade("Grade A", 1);
        _varietyQueries.Varieties[_varietyId] = _varietyQueries.Varieties[_varietyId] with { Status = MasterDataStatus.Inactive };

        var command = new UpdateHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, "Grade A Updated", 2, null, grade.RowVersion);

        var result = await _updateHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(grade.GradeName, Is.EqualTo("Grade A Updated"));
        });
    }

    [Test]
    public async Task Update_SameNameOnSameGrade_Succeeds()
    {
        var grade = CreateGrade("Grade A", 1);
        var command = new UpdateHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, "Grade A", 2, null, grade.RowVersion);

        var result = await _updateHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(grade.GradeOrder, Is.EqualTo(2));
            Assert.That(_gradeRepository.LastExistsByNameExcludeId, Is.EqualTo(grade.Id));
        });
    }

    [Test]
    public async Task Update_OrchardMissing_ReturnsMemberOrchardNotFound()
    {
        var grade = CreateGrade("Grade A", 1);
        var missingOrchardId = Guid.NewGuid();
        var command = new UpdateHarvestGradeCommand(missingOrchardId, _varietyId, grade.Id, "Grade B", 2, null, grade.RowVersion);

        var result = await _updateHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(missingOrchardId)));
            Assert.That(grade.GradeName, Is.EqualTo("Grade A"));
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Update_OrchardOfAnotherOwner_ReturnsMemberOrchardNotFound()
    {
        var foreignOwner = Guid.NewGuid();
        var foreignOrchard = MemberOrchard.Create("VO-HG-02", "Foreign Orchard", "Tien Giang", ownerId: foreignOwner);
        _orchardRepository.Orchards.Add(foreignOrchard);

        var grade = CreateGrade("Grade A", 1);
        var command = new UpdateHarvestGradeCommand(foreignOrchard.Id, _varietyId, grade.Id, "Grade B", 2, null, grade.RowVersion);

        var result = await _updateHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(foreignOrchard.Id)));
            Assert.That(grade.GradeName, Is.EqualTo("Grade A"));
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Update_VarietyMissing_ReturnsVarietyNotFound()
    {
        var grade = CreateGrade("Grade A", 1);
        var missingVarietyId = Guid.NewGuid();
        var command = new UpdateHarvestGradeCommand(_orchard.Id, missingVarietyId, grade.Id, "Grade B", 2, null, grade.RowVersion);

        var result = await _updateHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(VarietyErrors.NotFound(missingVarietyId)));
            Assert.That(grade.GradeName, Is.EqualTo("Grade A"));
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Update_GradeMissing_ReturnsHarvestGradeNotFound()
    {
        var missingGradeId = Guid.NewGuid();
        var command = new UpdateHarvestGradeCommand(_orchard.Id, _varietyId, missingGradeId, "Grade B", 2, null, []);

        var result = await _updateHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(HarvestGradeErrors.NotFound(missingGradeId)));
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Update_GradeOfAnotherVariety_ReturnsHarvestGradeNotFound()
    {
        var otherVarietyId = Guid.NewGuid();
        var grade = CreateGrade("Grade A", 1, varietyId: otherVarietyId);
        var command = new UpdateHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, "Grade B", 2, null, grade.RowVersion);

        var result = await _updateHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(HarvestGradeErrors.NotFound(grade.Id)));
            Assert.That(grade.GradeName, Is.EqualTo("Grade A"));
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Update_GradeOfAnotherOrchard_ReturnsHarvestGradeNotFound()
    {
        var otherOrchard = MemberOrchard.Create("VO-HG-99", "Other", "Ben Tre", ownerId: _owner);
        _orchardRepository.Orchards.Add(otherOrchard);
        var grade = CreateGrade("Grade A", 1, orchardId: otherOrchard.Id);

        var command = new UpdateHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, "Grade B", 2, null, grade.RowVersion);

        var result = await _updateHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(HarvestGradeErrors.NotFound(grade.Id)));
            Assert.That(grade.GradeName, Is.EqualTo("Grade A"));
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Update_StaleRowVersion_ReturnsConcurrencyConflict()
    {
        var grade = CreateGrade("Grade A", 1);
        var staleRowVersion = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        var command = new UpdateHarvestGradeCommand(_orchard.Id, _varietyId, grade.Id, "Grade B", 2, null, staleRowVersion);

        var result = await _updateHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            Assert.That(grade.GradeName, Is.EqualTo("Grade A"));
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Update_DuplicateNameOfAnotherGrade_ReturnsDuplicateName()
    {
        var grade1 = CreateGrade("Grade A", 1);
        CreateGrade("Grade B", 2);

        var command = new UpdateHarvestGradeCommand(_orchard.Id, _varietyId, grade1.Id, "GRADE B", 1, null, grade1.RowVersion);

        var result = await _updateHandler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(HarvestGradeErrors.DuplicateName));
            Assert.That(grade1.GradeName, Is.EqualTo("Grade A"));
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }
}
