using System.Text.Json;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropSeasons.Commands.ApplySeasonalCarePlan;
using HQSCare.Application.Features.CropSeasons.Commands.CreateCropSeason;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonDetail;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Application.UnitTests.Features.VarietyLifecycles;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.UnitTests.ParityGaps;

public sealed partial class SliceU3PlantsLifecycleSeasonAppParityGapTests
{
    // =========================================================================
    // Crop-Season-Management (UT-CSN-001..004, UT-CSN-006..015)
    // =========================================================================

    // UT-CSN-001
    [Test]
    public async Task CreateCropSeasonHandler_ValidCommandWithAndWithoutEndDate_CreatesSeasonAndAudit()
    {
        var ownerA = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var zone1 = CreateZoneForOrchard(orchardA, "Zone 1");
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, _) = BuildCropSeasonBaseline(orchardA.Id, varietyId);
        var utcNow = new DateTimeOffset(2026, 11, 15, 8, 30, 0, TimeSpan.Zero);

        async Task<(Result<CreateCropSeasonResponse> Result, FakeCropSeasonRepository Repo, FakeChangeHistoryRepository History)> RunAsync(DateOnly? endDate)
        {
            var cropSeasonRepo = new FakeCropSeasonRepository();
            var cropSeasonQueries = new RecordingCropSeasonQueries { HasActivePlantsResult = true };
            var orchardRepo = new FakeMemberOrchardRepository();
            orchardRepo.Orchards.Add(orchardA);
            var zoneRepo = new FakeZoneRepository();
            zoneRepo.Zones.Add(zone1);
            var varietyQueries = new FakeVarietyQueries();
            varietyQueries.Varieties[varietyId] = ActiveVariety(varietyId);
            var adoptionRepo = SeedDelivery(orchardA.Id, baseline);
            var lifecycleRepo = new FakeVarietyLifecycleRepository(adoptionRepo);
            lifecycleRepo.Lifecycles.Add(baseline);
            var historyRepo = new FakeChangeHistoryRepository();

            var handler = new CreateCropSeasonCommandHandler(
                cropSeasonRepo,
                cropSeasonQueries,
                orchardRepo,
                zoneRepo,
                varietyQueries,
                lifecycleRepo,
                historyRepo,
                new FakeCurrentUser(ownerA, roles: [HQSCare.Domain.Constants.Roles.CooperativeRepresentative]),
                new FakeTimeProvider(utcNow),
                new FakeClientIpProvider("192.0.2.55"), adoptionRepo);

            var cmd = BuildValidCreateCropSeasonCommand(
                orchardA.Id, zone1.Id, varietyId, lStage.Id, baseline.Id, sStage1.Id,
                endDate: endDate,
                seasonName: "  Spring Mango Season 2026  ") with
            {
                OneTimeDates = sStage1.CareActions.Where(a => a.Recurrence == CareActionRecurrence.OneTime)
                    .ToDictionary(a => a.Id, a => new DateOnly(2026, 11, 15))
            };

            var result = await handler.Handle(cmd, CancellationToken.None);
            return (result, cropSeasonRepo, historyRepo);
        }

        var expectedEndDate = new DateOnly(2027, 5, 15);
        var (resWithEnd, repoWithEnd, historyWithEnd) = await RunAsync(expectedEndDate);
        var (resNullEnd, repoNullEnd, historyNullEnd) = await RunAsync(null);

        Assert.That(resWithEnd.IsSuccess, Is.True);
        Assert.That(resNullEnd.IsSuccess, Is.True);
        Assert.That(historyWithEnd.Entries, Has.Count.EqualTo(1));
        Assert.That(historyNullEnd.Entries, Has.Count.EqualTo(1));

        var entry = historyWithEnd.Entries[0];
        using var newDoc = JsonDocument.Parse(entry.NewValues!);

        Assert.Multiple(() =>
        {
            Assert.That(resWithEnd.Value.Status, Is.EqualTo("Active"));
            Assert.That(resWithEnd.Value.SeasonName, Is.EqualTo("Spring Mango Season 2026"));
            Assert.That(resWithEnd.Value.StartDate, Is.EqualTo(new DateOnly(2026, 11, 15)));
            Assert.That(resWithEnd.Value.EndDate, Is.EqualTo(expectedEndDate));
            Assert.That(resWithEnd.Value.BaselineLifecycleId, Is.EqualTo(baseline.Id));
            Assert.That(resWithEnd.Value.InitialSeasonalStageId, Is.EqualTo(sStage1.Id));
            Assert.That(repoWithEnd.CropSeasons, Has.Count.EqualTo(1));
            Assert.That(repoWithEnd.CropSeasons[0].Id, Is.EqualTo(resWithEnd.Value.Id));

            Assert.That(resNullEnd.Value.Status, Is.EqualTo("Active"));
            Assert.That(resNullEnd.Value.SeasonName, Is.EqualTo("Spring Mango Season 2026"));
            Assert.That(resNullEnd.Value.EndDate, Is.Null);
            Assert.That(repoNullEnd.CropSeasons, Has.Count.EqualTo(1));

            Assert.That(entry.EntityType, Is.EqualTo("CropSeason"));
            Assert.That(entry.EntityId, Is.EqualTo(resWithEnd.Value.Id));
            Assert.That(entry.Action, Is.EqualTo("Create"));
            Assert.That(entry.ChangedBy, Is.EqualTo(ownerA));
            Assert.That(entry.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(entry.ChangedAt, Is.EqualTo(utcNow));
            Assert.That(entry.ClientIp, Is.EqualTo("192.0.2.55"));
            Assert.That(newDoc.RootElement.GetProperty("seasonName").GetString(), Is.EqualTo("Spring Mango Season 2026"));
            Assert.That(newDoc.RootElement.GetProperty("status").GetString(), Is.EqualTo("Active"));
        });
    }

    // UT-CSN-002
    [Test]
    public async Task CreateCropSeasonHandler_MissingForeignOrCrossOrchardReferences_FailWithoutWrites()
    {
        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var otherOwnedOrchard = MemberOrchard.Create("Other Owned Orchard", "Addr", ownerId: ownerA);
        var orchardB = MemberOrchard.Create("Orchard B", "Addr", ownerId: ownerB);
        var varietyId = Guid.NewGuid();

        var zoneA = CreateZoneForOrchard(orchardA, "Zone A");
        var zoneOtherOwned = CreateZoneForOrchard(otherOwnedOrchard, "Zone A2");
        var zoneB = CreateZoneForOrchard(orchardB, "Zone B");

        var (baselineA, lStageA, sStageA, _, _, _) = BuildCropSeasonBaseline(orchardA.Id, varietyId);
        var effectiveDate = new DateOnly(2026, 1, 1);
        var draft = VarietyLifecycle.CreateDraft(varietyId, "VG-MANGO-DRAFT", "Draft Mango Protocol", effectiveDate).Value;
        var draftStage = draft.AddLifecycleStage(10, "Productive tree").Value;
        var draftSeasonal = draftStage.AddSeasonalStage(10, "Flowering").Value;
        var designatedProtocol = VarietyLifecycle.CreatePublished(
            varietyId, "VG-MANGO-DESIGNATED", "Designated Mango Protocol", effectiveDate, effectiveDate,
            Guid.NewGuid(), "Cooperative Representative", "Chief Agronomist", "VG-CERT-001", _vlcUtcNow,
            scopeType: ProtocolScopeType.DesignatedOrchards).Value;
        var designatedStage = designatedProtocol.AddLifecycleStage(10, "Productive tree").Value;
        var designatedSeasonal = designatedStage.AddSeasonalStage(10, "Flowering").Value;

        async Task<Result<CreateCropSeasonResponse>> ExecuteCaseAsync(
            Guid orchardId, Guid zoneId, Guid varId, Guid lStageId, Guid baselineId, Guid sStageId, bool includeVariety = true)
        {
            var cropSeasonRepo = new FakeCropSeasonRepository();
            var cropSeasonQueries = new RecordingCropSeasonQueries { HasActivePlantsResult = true };
            var orchardRepo = new FakeMemberOrchardRepository();
            orchardRepo.Orchards.AddRange([orchardA, otherOwnedOrchard, orchardB]);
            var zoneRepo = new FakeZoneRepository();
            zoneRepo.Zones.AddRange([zoneA, zoneOtherOwned, zoneB]);
            var varietyQueries = new FakeVarietyQueries();
            if (includeVariety)
            {
                varietyQueries.Varieties[varId] = ActiveVariety(varId);
            }

            var adoptionRepo = new FakeProtocolAdoptionRepository();
            adoptionRepo.Adoptions.Add(ProtocolAdoption.Create(designatedProtocol.Id, orchardB.Id, _vlcUtcNow));
            var lifecycleRepo = new FakeVarietyLifecycleRepository(adoptionRepo);
            lifecycleRepo.Lifecycles.AddRange([baselineA, draft, designatedProtocol]);
            var historyRepo = new FakeChangeHistoryRepository();

            var handler = new CreateCropSeasonCommandHandler(
                cropSeasonRepo, cropSeasonQueries, orchardRepo, zoneRepo, varietyQueries, lifecycleRepo, historyRepo,
                new FakeCurrentUser(ownerA, roles: [HQSCare.Domain.Constants.Roles.CooperativeRepresentative]), new FakeTimeProvider(_vlcUtcNow), new FakeClientIpProvider("127.0.0.1"), adoptionRepo);

            var result = await handler.Handle(
                BuildValidCreateCropSeasonCommand(orchardId, zoneId, varId, lStageId, baselineId, sStageId),
                CancellationToken.None);

            Assert.That(cropSeasonRepo.CropSeasons, Is.Empty);
            Assert.That(historyRepo.Entries, Is.Empty);
            return result;
        }

        var missingOrchardId = Guid.NewGuid();
        var missingVarietyId = Guid.NewGuid();
        var missingZoneId = Guid.NewGuid();
        var missingBaselineId = Guid.NewGuid();

        var r1 = await ExecuteCaseAsync(missingOrchardId, zoneA.Id, varietyId, lStageA.Id, baselineA.Id, sStageA.Id);
        var r2 = await ExecuteCaseAsync(orchardB.Id, zoneB.Id, varietyId, designatedStage.Id, designatedProtocol.Id, designatedSeasonal.Id);
        var r3 = await ExecuteCaseAsync(orchardA.Id, zoneA.Id, missingVarietyId, lStageA.Id, baselineA.Id, sStageA.Id, includeVariety: false);
        var r4 = await ExecuteCaseAsync(orchardA.Id, missingZoneId, varietyId, lStageA.Id, baselineA.Id, sStageA.Id);
        var r5 = await ExecuteCaseAsync(orchardA.Id, zoneB.Id, varietyId, lStageA.Id, baselineA.Id, sStageA.Id);
        var r6 = await ExecuteCaseAsync(orchardA.Id, zoneOtherOwned.Id, varietyId, lStageA.Id, baselineA.Id, sStageA.Id);
        var r7 = await ExecuteCaseAsync(orchardA.Id, zoneA.Id, varietyId, lStageA.Id, missingBaselineId, sStageA.Id);
        var r8 = await ExecuteCaseAsync(orchardA.Id, zoneA.Id, varietyId, designatedStage.Id, designatedProtocol.Id, designatedSeasonal.Id);
        var r9 = await ExecuteCaseAsync(orchardA.Id, zoneA.Id, varietyId, draftStage.Id, draft.Id, draftSeasonal.Id);

        Assert.Multiple(() =>
        {
            Assert.That(r1.IsFailure, Is.True);
            Assert.That(r1.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(r2.IsFailure, Is.True);
            Assert.That(r2.Error.Code, Is.EqualTo(CropSeasonErrors.InvalidDates.Code));
            Assert.That(r3.IsFailure, Is.True);
            Assert.That(r3.Error.Code, Is.EqualTo(VarietyErrors.NotFoundCode));
            Assert.That(r4.IsFailure, Is.True);
            Assert.That(r4.Error.Code, Is.EqualTo(ZoneErrors.NotFoundCode));
            Assert.That(r5.IsFailure, Is.True);
            Assert.That(r5.Error.Code, Is.EqualTo(ZoneErrors.NotFoundCode));
            Assert.That(r6.IsFailure, Is.True);
            Assert.That(r6.Error.Code, Is.EqualTo(ZoneErrors.NotFoundCode));
            Assert.That(r7.IsFailure, Is.True);
            Assert.That(r7.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));
            Assert.That(r8.IsFailure, Is.True);
            Assert.That(r8.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));
            Assert.That(r9.IsFailure, Is.True);
            Assert.That(r9.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));
        });
    }

    // UT-CSN-003
    [Test]
    public async Task CreateCropSeasonHandler_BusinessRuleFailures_ReturnExactCodesWithoutWrites()
    {
        var ownerA = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var zone1 = CreateZoneForOrchard(orchardA, "Zone 1");
        var mangoVarietyId = Guid.NewGuid();
        var pomeloVarietyId = Guid.NewGuid();
        var (mangoBaseline, mangoLStage, mangoSStage1, _, _, _) = BuildCropSeasonBaseline(orchardA.Id, mangoVarietyId);
        var (pomeloBaseline, pomeloLStage, pomeloSStage1, _, _, _) = BuildCropSeasonBaseline(orchardA.Id, pomeloVarietyId);

        async Task<Result<CreateCropSeasonResponse>> ExecuteCaseAsync(
            bool hasActiveSeason = false,
            bool hasActivePlants = true,
            Guid? baselineId = null,
            Guid? lifecycleStageId = null,
            Guid? initialSeasonalStageId = null,
            DateOnly? endDate = null)
        {
            var cropSeasonRepo = new FakeCropSeasonRepository { HasActiveSeasonResult = hasActiveSeason };
            var cropSeasonQueries = new RecordingCropSeasonQueries { HasActivePlantsResult = hasActivePlants };
            var orchardRepo = new FakeMemberOrchardRepository();
            orchardRepo.Orchards.Add(orchardA);
            var zoneRepo = new FakeZoneRepository();
            zoneRepo.Zones.Add(zone1);
            var varietyQueries = new FakeVarietyQueries();
            varietyQueries.Varieties[mangoVarietyId] = ActiveVariety(mangoVarietyId, "Mango");
            varietyQueries.Varieties[pomeloVarietyId] = ActiveVariety(pomeloVarietyId, "Pomelo");
            var adoptionRepo = SeedDelivery(orchardA.Id, mangoBaseline, pomeloBaseline);
            var lifecycleRepo = new FakeVarietyLifecycleRepository(adoptionRepo);
            lifecycleRepo.Lifecycles.AddRange([mangoBaseline, pomeloBaseline]);
            var historyRepo = new FakeChangeHistoryRepository();

            var handler = new CreateCropSeasonCommandHandler(
                cropSeasonRepo, cropSeasonQueries, orchardRepo, zoneRepo, varietyQueries, lifecycleRepo, historyRepo,
                new FakeCurrentUser(ownerA, roles: [HQSCare.Domain.Constants.Roles.CooperativeRepresentative]), new FakeTimeProvider(_vlcUtcNow), new FakeClientIpProvider("127.0.0.1"),
                adoptionRepo);

            var cmd = BuildValidCreateCropSeasonCommand(
                orchardA.Id,
                zone1.Id,
                mangoVarietyId,
                lifecycleStageId ?? mangoLStage.Id,
                baselineId ?? mangoBaseline.Id,
                initialSeasonalStageId ?? mangoSStage1.Id,
                endDate: endDate);

            var result = await handler.Handle(cmd, CancellationToken.None);
            Assert.That(cropSeasonRepo.CropSeasons, Is.Empty);
            Assert.That(historyRepo.Entries, Is.Empty);
            return result;
        }

        var r1 = await ExecuteCaseAsync(hasActiveSeason: true);
        var r2 = await ExecuteCaseAsync(hasActivePlants: false);
        var r3 = await ExecuteCaseAsync(baselineId: pomeloBaseline.Id, lifecycleStageId: pomeloLStage.Id, initialSeasonalStageId: pomeloSStage1.Id);
        var r4 = await ExecuteCaseAsync(lifecycleStageId: Guid.NewGuid());
        var r5 = await ExecuteCaseAsync(initialSeasonalStageId: Guid.NewGuid());
        var r6 = await ExecuteCaseAsync(endDate: new DateOnly(2026, 11, 14));

        Assert.Multiple(() =>
        {
            Assert.That(r1.IsFailure, Is.True);
            Assert.That(r1.Error, Is.EqualTo(CropSeasonErrors.ActiveSeasonAlreadyExists));
            Assert.That(r2.IsFailure, Is.True);
            Assert.That(r2.Error, Is.EqualTo(CropSeasonErrors.NoActivePlantsInZone));
            Assert.That(r3.IsFailure, Is.True);
            Assert.That(r3.Error.Code, Is.EqualTo(CropSeasonErrors.VarietyMismatch.Code));
            Assert.That(r4.IsFailure, Is.True);
            Assert.That(r4.Error.Code, Is.EqualTo(CropSeasonErrors.LifecycleStageNotFound.Code));
            Assert.That(r5.IsFailure, Is.True);
            Assert.That(r5.Error, Is.EqualTo(CropSeasonErrors.InitialSeasonalStageMismatch));
            Assert.That(r6.IsFailure, Is.True);
            Assert.That(r6.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
        });
    }

    // UT-CSN-004
    [Test]
    public void CreateCropSeasonValidator_GuidEmptyWhitespaceAndBoundaryControls_ValidateCorrectly()
    {
        var validator = new CreateCropSeasonCommandValidator();
        var validCmd = BuildValidCreateCropSeasonCommand(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            endDate: new DateOnly(2027, 5, 15));

        validator.TestValidate(validCmd with { MemberOrchardId = Guid.Empty })
            .ShouldHaveValidationErrorFor(x => x.MemberOrchardId)
            .WithErrorCode(CropSeasonValidationCodes.MemberOrchardIdRequired);
        validator.TestValidate(validCmd with { ZoneId = Guid.Empty })
            .ShouldHaveValidationErrorFor(x => x.ZoneId)
            .WithErrorCode(CropSeasonValidationCodes.ZoneIdRequired);
        validator.TestValidate(validCmd with { VarietyId = Guid.Empty })
            .ShouldHaveValidationErrorFor(x => x.VarietyId)
            .WithErrorCode(CropSeasonValidationCodes.VarietyIdRequired);
        validator.TestValidate(validCmd with { CurrentLifecycleStageId = Guid.Empty })
            .ShouldHaveValidationErrorFor(x => x.CurrentLifecycleStageId)
            .WithErrorCode(CropSeasonValidationCodes.CurrentLifecycleStageIdRequired);
        validator.TestValidate(validCmd with { BaselineLifecycleId = Guid.Empty })
            .ShouldHaveValidationErrorFor(x => x.BaselineLifecycleId)
            .WithErrorCode(CropSeasonValidationCodes.BaselineLifecycleIdRequired);
        validator.TestValidate(validCmd with { InitialSeasonalStageId = Guid.Empty })
            .ShouldHaveValidationErrorFor(x => x.InitialSeasonalStageId)
            .WithErrorCode(CropSeasonValidationCodes.InitialSeasonalStageIdRequired);

        foreach (var blankName in _nullEmptyWhitespaceValues)
        {
            var res = validator.TestValidate(validCmd with { SeasonName = blankName });
            res.ShouldHaveValidationErrorFor(x => x.SeasonName)
                .WithErrorCode(CropSeasonValidationCodes.SeasonNameRequired);
            Assert.That(res.Errors.Select(e => e.ErrorCode), Does.Not.Contain(CropSeasonValidationCodes.SeasonNameTooLong));
        }

        validator.TestValidate(validCmd with { SeasonName = new string('S', 150) }).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(validCmd with { EndDate = validCmd.StartDate }).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(validCmd with { EndDate = null }).ShouldNotHaveAnyValidationErrors();
    }

    private static FakeProtocolAdoptionRepository SeedDelivery(Guid orchardId, params VarietyLifecycle[] protocols)
    {
        var repository = new FakeProtocolAdoptionRepository();
        foreach (var protocol in protocols)
        {
            repository.Adoptions.Add(ProtocolAdoption.Create(protocol.Id, orchardId, protocol.ApprovedAt!.Value));
        }
        return repository;
    }

    private static ApplySeasonalCarePlanCommandHandler CreateApplyHandler(
        FakeCropSeasonRepository repository, FakeChangeHistoryRepository history, Guid ownerId, string ipAddress)
    {
        var season = repository.CropSeasons.SingleOrDefault();
        var lifecycles = new FakeVarietyLifecycleRepository();
        var adoptions = new FakeProtocolAdoptionRepository();
        if (season?.BaselineLifecycle is { ApprovedAt: not null } protocol)
        {
            lifecycles.Lifecycles.Add(protocol);
            adoptions = SeedDelivery(season.Zone!.MemberOrchardId, protocol);
        }

        return new ApplySeasonalCarePlanCommandHandler(repository, history, new FakeCurrentUser(ownerId, roles: [HQSCare.Domain.Constants.Roles.CooperativeRepresentative]),
            new FakeTimeProvider(_csnVietnamApplyUtcNow), new FakeClientIpProvider(ipAddress),
            adoptions, lifecycles, new RecordingCropSeasonQueries { HasActivePlantsResult = true });
    }

    // UT-CSN-006
    [Test]
    public async Task ApplySeasonalCarePlanHandler_ValidAndZeroActionCases_AppliesPinnedBaselineAndAudits()
    {
        var ownerA = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var zone1 = CreateZoneForOrchard(orchardA, "Zone 1");
        var varietyId = Guid.NewGuid();

        // Standard 2-stage fixture pinning V1 while V2 also exists
        var (v1, lStage1, sStage1, sStage2, recAction, oneTimeAction) = BuildCropSeasonBaseline(orchardA.Id, varietyId, version: 1);
        var (v2, _, _, _, _, _) = BuildCropSeasonBaseline(orchardA.Id, varietyId, version: 2);
        var season1 = CreateSeededCropSeason(zone1, v1, lStage1, sStage1, new DateOnly(2026, 11, 15), new DateOnly(2027, 5, 15));

        var repo1 = new FakeCropSeasonRepository();
        repo1.CropSeasons.Add(season1);
        var history1 = new FakeChangeHistoryRepository();
        var handler1 = CreateApplyHandler(repo1, history1, ownerA, "192.0.2.66");

        var oneTimeDate = new DateOnly(2026, 11, 20);
        var result1 = await handler1.Handle(
            new ApplySeasonalCarePlanCommand(
                season1.Id,
                _validRowVersion,
                new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = oneTimeDate },
                null),
            CancellationToken.None);

        // Zero care actions in initial stage fixture
        var (vZero, lZero, sZero1, _, _, _) = BuildCropSeasonBaseline(orchardA.Id, varietyId, version: 1, includeInitialActions: false);
        var seasonZero = CreateSeededCropSeason(zone1, vZero, lZero, sZero1, new DateOnly(2026, 11, 15), new DateOnly(2027, 5, 15));

        var repo2 = new FakeCropSeasonRepository();
        repo2.CropSeasons.Add(seasonZero);
        var history2 = new FakeChangeHistoryRepository();
        var handler2 = CreateApplyHandler(repo2, history2, ownerA, "192.0.2.66");

        var result2 = await handler2.Handle(
            new ApplySeasonalCarePlanCommand(seasonZero.Id, _validRowVersion, null, null),
            CancellationToken.None);

        Assert.That(result1.IsSuccess, Is.True);
        Assert.That(result2.IsSuccess, Is.True);
        Assert.That(history1.Entries, Has.Count.EqualTo(1));

        var activeStageEntity = season1.Stages.First(s => s.SeasonalStageId == sStage1.Id);
        var nextStageEntity = season1.Stages.First(s => s.SeasonalStageId == sStage2.Id);
        var entry1 = history1.Entries[0];
        using var newDoc = JsonDocument.Parse(entry1.NewValues!);

        Assert.Multiple(() =>
        {
            Assert.That(v2.Version, Is.EqualTo(2));
            Assert.That(result1.Value.CropSeasonId, Is.EqualTo(season1.Id));
            Assert.That(result1.Value.PlanId, Is.EqualTo(season1.CarePlan!.Id));
            Assert.That(result1.Value.LifecycleVersion, Is.EqualTo(1));
            Assert.That(result1.Value.AppliedDate, Is.EqualTo(_csnVietnamApplyDate));
            Assert.That(result1.Value.Warnings, Is.EqualTo(_applyExpectedWarningsEmpty));

            Assert.That(result1.Value.ActiveStage.StageId, Is.EqualTo(activeStageEntity.Id).And.Not.EqualTo(sStage1.Id));
            Assert.That(result1.Value.ActiveStage.Status, Is.EqualTo("Active"));
            Assert.That(result1.Value.ActiveStage.ExpectedReviewDate, Is.EqualTo(new DateOnly(2027, 5, 15)));
            Assert.That(result1.Value.ActiveStage.ExpectedCares, Has.Count.EqualTo(2));
            Assert.That(result1.Value.ActiveStage.ExpectedCares.Single(e => e.CareActionId == recAction.Id).ExpectedDate,
                Is.EqualTo(new DateOnly(2026, 11, 15)));
            Assert.That(result1.Value.ActiveStage.ExpectedCares.Single(e => e.CareActionId == oneTimeAction.Id).ExpectedDate,
                Is.EqualTo(oneTimeDate));

            Assert.That(nextStageEntity.Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));
            Assert.That(repo1.LastOriginalRowVersion, Is.EqualTo(_validRowVersionBytes));
            Assert.That(repo1.TrackedCarePlans, Has.Count.EqualTo(1));
            Assert.That(repo1.TrackedCarePlans[0].Season, Is.SameAs(season1));
            Assert.That(repo1.TrackedCarePlans[0].NewStages, Has.Count.EqualTo(2));

            Assert.That(entry1.EntityType, Is.EqualTo("CropSeason"));
            Assert.That(entry1.EntityId, Is.EqualTo(season1.Id));
            Assert.That(entry1.Action, Is.EqualTo("Update"));
            Assert.That(entry1.ChangedFields, Is.EqualTo("CarePlanId,ActiveCropSeasonStageId,ExpectedCaresCount"));
            Assert.That(entry1.Reason, Is.Null);
            Assert.That(entry1.ChangedBy, Is.EqualTo(ownerA));
            Assert.That(entry1.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(entry1.ChangedAt, Is.EqualTo(_csnVietnamApplyUtcNow));
            Assert.That(entry1.ClientIp, Is.EqualTo("192.0.2.66"));
            Assert.That(newDoc.RootElement.GetProperty("expectedCaresCount").GetInt32(), Is.EqualTo(2));

            Assert.That(result2.Value.Warnings, Is.EqualTo(_applyExpectedWarningsNoActions));
            Assert.That(result2.Value.ActiveStage.ExpectedCares, Is.Empty);
        });
    }

    // UT-CSN-007
    [Test]
    public async Task ApplySeasonalCarePlanHandler_GuardPrecedence_EnforcesNotFoundConflictAlreadyAppliedAndInactive()
    {
        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var orchardB = MemberOrchard.Create("Orchard B", "Addr", ownerId: ownerB);
        var zoneA = CreateZoneForOrchard(orchardA, "Zone A");
        var zoneB = CreateZoneForOrchard(orchardB, "Zone B");
        var varietyId = Guid.NewGuid();

        var (baselineA, lStageA, sStageA, _, _, oneTimeA) = BuildCropSeasonBaseline(orchardA.Id, varietyId);
        var (baselineB, lStageB, sStageB, _, _, _) = BuildCropSeasonBaseline(orchardB.Id, varietyId);

        async Task<Result<ApplySeasonalCarePlanResponse>> ExecuteCaseAsync(
            CropSeason? season, Guid targetId, string? rowVersion)
        {
            var repo = new FakeCropSeasonRepository();
            if (season is not null)
            {
                repo.CropSeasons.Add(season);
            }

            var history = new FakeChangeHistoryRepository();
            var handler = CreateApplyHandler(repo, history, ownerA, "127.0.0.1");

            var res = await handler.Handle(
                new ApplySeasonalCarePlanCommand(targetId, rowVersion, new Dictionary<Guid, DateOnly> { [oneTimeA.Id] = new DateOnly(2026, 11, 20) }),
                CancellationToken.None);

            Assert.That(repo.TrackedCarePlans, Is.Empty);
            Assert.That(history.Entries, Is.Empty);
            return res;
        }

        // (1) Missing & foreign season with stale token
        var missingResult = await ExecuteCaseAsync(null, Guid.NewGuid(), _staleRowVersion);
        var foreignSeason = CreateSeededCropSeason(zoneB, baselineB, lStageB, sStageB);
        var foreignResult = await ExecuteCaseAsync(foreignSeason, foreignSeason.Id, _staleRowVersion);

        // (2) Owned applied/closed season with mismatched 8-byte token
        var appliedStaleSeason = CreateSeededCropSeason(zoneA, baselineA, lStageA, sStageA);
        Assert.That(appliedStaleSeason.ApplyCarePlan(
            baselineA, new DateOnly(2026, 11, 16), new Dictionary<Guid, DateOnly> { [oneTimeA.Id] = new DateOnly(2026, 11, 20) }).IsSuccess, Is.True);
        Assert.That(appliedStaleSeason.CloseSeason(new DateOnly(2027, 5, 15), allTasksFinishedOrCancelled: true).IsSuccess, Is.True);
        var staleResult = await ExecuteCaseAsync(appliedStaleSeason, appliedStaleSeason.Id, _staleRowVersion);

        // (3) Owned applied season with matching token (even if closed)
        var appliedSeason = CreateSeededCropSeason(zoneA, baselineA, lStageA, sStageA);
        Assert.That(appliedSeason.ApplyCarePlan(
            baselineA, new DateOnly(2026, 11, 16), new Dictionary<Guid, DateOnly> { [oneTimeA.Id] = new DateOnly(2026, 11, 20) }).IsSuccess, Is.True);
        var alreadyAppliedResult = await ExecuteCaseAsync(appliedSeason, appliedSeason.Id, _validRowVersion);

        // (4) Owned unapplied Closed season with matching token -> SeasonNotActive
        var closedUnapplied = CreateSeededCropSeason(zoneA, baselineA, lStageA, sStageA);
        Assert.That(closedUnapplied.CloseSeason(new DateOnly(2027, 5, 15), allTasksFinishedOrCancelled: true).IsSuccess, Is.True);
        var closedUnappliedResult = await ExecuteCaseAsync(closedUnapplied, closedUnapplied.Id, _validRowVersion);

        // (5) Unparseable RowVersion directly at handler -> Common.ConcurrencyConflict
        var activeUnapplied = CreateSeededCropSeason(zoneA, baselineA, lStageA, sStageA);
        var badTokenResult = await ExecuteCaseAsync(activeUnapplied, activeUnapplied.Id, "not-base64!");

        Assert.Multiple(() =>
        {
            Assert.That(missingResult.IsFailure, Is.True);
            Assert.That(missingResult.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(missingResult.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));

            Assert.That(foreignResult.IsFailure, Is.True);
            Assert.That(foreignResult.Error.Type, Is.EqualTo(ErrorType.Conflict));
            Assert.That(foreignResult.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));

            Assert.That(staleResult.IsFailure, Is.True);
            Assert.That(staleResult.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));

            Assert.That(alreadyAppliedResult.IsFailure, Is.True);
            Assert.That(alreadyAppliedResult.Error, Is.EqualTo(CropSeasonErrors.CarePlanAlreadyApplied));

            Assert.That(closedUnappliedResult.IsFailure, Is.True);
            Assert.That(closedUnappliedResult.Error, Is.EqualTo(CropSeasonErrors.SeasonNotActive));

            Assert.That(badTokenResult.IsFailure, Is.True);
            Assert.That(badTokenResult.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
        });
    }

    // UT-CSN-008
    [Test]
    public async Task ApplySeasonalCarePlanHandler_BaselineAndDateFailures_ReturnExactCodesWithoutWrites()
    {
        var ownerA = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var zone1 = CreateZoneForOrchard(orchardA, "Zone 1");
        var varietyId = Guid.NewGuid();
        var startDate = new DateOnly(2026, 11, 15);
        var endDate = new DateOnly(2027, 5, 15);

        async Task<Result<ApplySeasonalCarePlanResponse>> RunWithFixtureAsync(
            Action<CropSeason, VarietyLifecycle, LifecycleStage, SeasonalStage, SeasonalStage, CareAction, CareAction>? customize,
            Func<CareAction, CareAction, SeasonalStage, SeasonalStage, (IReadOnlyDictionary<Guid, DateOnly>? OneTime, IReadOnlyDictionary<Guid, DateOnly>? Review)> buildInputs)
        {
            var (baseline, lStage, sStage1, sStage2, recAction, oneTimeAction) = BuildCropSeasonBaseline(orchardA.Id, varietyId);
            var season = CreateSeededCropSeason(zone1, baseline, lStage, sStage1, startDate, endDate);
            customize?.Invoke(season, baseline, lStage, sStage1, sStage2, recAction, oneTimeAction);

            var (oneTimeDates, expectedReviewDates) = buildInputs(recAction, oneTimeAction, sStage1, sStage2);
            var repo = new FakeCropSeasonRepository();
            repo.CropSeasons.Add(season);
            var history = new FakeChangeHistoryRepository();
            var handler = CreateApplyHandler(repo, history, ownerA, "127.0.0.1");

            var result = await handler.Handle(
                new ApplySeasonalCarePlanCommand(season.Id, _validRowVersion, oneTimeDates, expectedReviewDates),
                CancellationToken.None);

            Assert.That(repo.TrackedCarePlans, Is.Empty);
            Assert.That(history.Entries, Is.Empty);
            return result;
        }

        // (1) Missing BaselineLifecycle
        var r1 = await RunWithFixtureAsync(
            (season, _, _, _, _, _, _) =>
                typeof(CropSeason).GetProperty(nameof(CropSeason.BaselineLifecycle))!.SetValue(season, null),
            (_, ot, _, _) => (new Dictionary<Guid, DateOnly> { [ot.Id] = startDate.AddDays(5) }, null));

        // (2) Missing CurrentLifecycleStageId in baseline
        var r2 = await RunWithFixtureAsync(
            (season, _, _, _, _, _, _) =>
            {
                var emptyBaseline = VarietyLifecycle.Create(orchardA.Id, varietyId, new DateOnly(2026, 1, 1)).Value;
                typeof(CropSeason).GetProperty(nameof(CropSeason.BaselineLifecycle))!.SetValue(season, emptyBaseline);
            },
            (_, ot, _, _) => (new Dictionary<Guid, DateOnly> { [ot.Id] = startDate.AddDays(5) }, null));

        // (3) CurrentLifecycleStage has 0 SeasonalStages
        var r3 = await RunWithFixtureAsync(
            (season, _, _, _, _, _, _) =>
            {
                var altBaseline = VarietyLifecycle.Create(orchardA.Id, varietyId, new DateOnly(2026, 1, 1)).Value;
                var altLStage = altBaseline.AddLifecycleStage(10, "Empty Stage").Value;
                SetId(altLStage, season.CurrentLifecycleStageId);
                typeof(CropSeason).GetProperty(nameof(CropSeason.BaselineLifecycle))!.SetValue(season, altBaseline);
            },
            (_, ot, _, _) => (new Dictionary<Guid, DateOnly> { [ot.Id] = startDate.AddDays(5) }, null));

        // (4) Missing InitialSeasonalStageId in CurrentLifecycleStage
        var r4 = await RunWithFixtureAsync(
            (season, _, _, _, _, _, _) =>
            {
                var altBaseline = VarietyLifecycle.Create(orchardA.Id, varietyId, new DateOnly(2026, 1, 1)).Value;
                var altLStage = altBaseline.AddLifecycleStage(10, "Stage").Value;
                SetId(altLStage, season.CurrentLifecycleStageId);
                altLStage.AddSeasonalStage(10, "Different Seasonal");
                typeof(CropSeason).GetProperty(nameof(CropSeason.BaselineLifecycle))!.SetValue(season, altBaseline);
            },
            (_, ot, _, _) => (new Dictionary<Guid, DateOnly> { [ot.Id] = startDate.AddDays(5) }, null));

        // (5) oneTimeDates contains unknown ID, other-stage OneTime action ID, or Recurring action ID
        var r5Unknown = await RunWithFixtureAsync(
            null,
            (_, _, _, _) => (new Dictionary<Guid, DateOnly> { [Guid.NewGuid()] = startDate.AddDays(5) }, null));
        var otherStageOneTimeId = Guid.Empty;
        var r5OtherStage = await RunWithFixtureAsync(
            (_, _, _, _, s2, _, _) =>
            {
                otherStageOneTimeId = s2.AddCareAction("Harvest prep", CareActionRecurrence.OneTime, null, "Pre-harvest").Value.Id;
            },
            (_, _, _, _) => (new Dictionary<Guid, DateOnly> { [otherStageOneTimeId] = startDate.AddDays(5) }, null));
        var r5Recurring = await RunWithFixtureAsync(
            null,
            (rec, _, _, _) => (new Dictionary<Guid, DateOnly> { [rec.Id] = startDate.AddDays(5) }, null));

        // (6) Missing required OneTime action ID
        var r6 = await RunWithFixtureAsync(null, (_, _, _, _) => (null, null));

        // (7) expectedReviewDates contains unknown seasonal stage ID or other-lifecycle-stage ID
        var r7 = await RunWithFixtureAsync(
            null,
            (_, ot, _, _) => (
                new Dictionary<Guid, DateOnly> { [ot.Id] = startDate.AddDays(5) },
                new Dictionary<Guid, DateOnly> { [Guid.NewGuid()] = startDate.AddDays(20) }));
        var otherLifecycleSeasonalId = Guid.Empty;
        var r7OtherLifecycleStage = await RunWithFixtureAsync(
            (_, b, _, _, _, _, _) =>
            {
                var otherLStage = b.AddLifecycleStage(20, "Mature tree").Value;
                otherLifecycleSeasonalId = otherLStage.AddSeasonalStage(10, "Post-harvest").Value.Id;
            },
            (_, ot, _, _) => (
                new Dictionary<Guid, DateOnly> { [ot.Id] = startDate.AddDays(5) },
                new Dictionary<Guid, DateOnly> { [otherLifecycleSeasonalId] = startDate.AddDays(20) }));

        // (8) oneTimeDates or expectedReviewDates outside [StartDate, EndDate]
        var r8OneTimeBefore = await RunWithFixtureAsync(
            null,
            (_, ot, _, _) => (new Dictionary<Guid, DateOnly> { [ot.Id] = startDate.AddDays(-1) }, null));
        var r8OneTimeAfter = await RunWithFixtureAsync(
            null,
            (_, ot, _, _) => (new Dictionary<Guid, DateOnly> { [ot.Id] = endDate.AddDays(1) }, null));
        var r8ReviewBefore = await RunWithFixtureAsync(
            null,
            (_, ot, s1, _) => (
                new Dictionary<Guid, DateOnly> { [ot.Id] = startDate.AddDays(5) },
                new Dictionary<Guid, DateOnly> { [s1.Id] = startDate.AddDays(-1) }));
        var r8ReviewAfter = await RunWithFixtureAsync(
            null,
            (_, ot, _, s2) => (
                new Dictionary<Guid, DateOnly> { [ot.Id] = startDate.AddDays(5) },
                new Dictionary<Guid, DateOnly> { [s2.Id] = endDate.AddDays(1) }));

        Assert.Multiple(() =>
        {
            Assert.That(r1.IsFailure, Is.True);
            Assert.That(r1.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));

            Assert.That(r2.IsFailure, Is.True);
            Assert.That(r2.Error.Code, Is.EqualTo(CropSeasonErrors.LifecycleStageNotFound.Code));

            Assert.That(r3.IsFailure, Is.True);
            Assert.That(r3.Error, Is.EqualTo(VarietyLifecycleErrors.SeasonalStagesRequired));

            Assert.That(r4.IsFailure, Is.True);
            Assert.That(r4.Error, Is.EqualTo(CropSeasonErrors.InitialSeasonalStageMismatch));

            Assert.That(r5Unknown.IsFailure, Is.True);
            Assert.That(r5Unknown.Error, Is.EqualTo(CropSeasonErrors.InvalidCareActionInOneTimeDates));

            Assert.That(r5OtherStage.IsFailure, Is.True);
            Assert.That(r5OtherStage.Error, Is.EqualTo(CropSeasonErrors.InvalidCareActionInOneTimeDates));

            Assert.That(r5Recurring.IsFailure, Is.True);
            Assert.That(r5Recurring.Error, Is.EqualTo(CropSeasonErrors.InvalidCareActionInOneTimeDates));

            Assert.That(r6.IsFailure, Is.True);
            Assert.That(r6.Error, Is.EqualTo(CropSeasonErrors.OneTimeExpectedDateRequired));

            Assert.That(r7.IsFailure, Is.True);
            Assert.That(r7.Error, Is.EqualTo(CropSeasonErrors.InvalidSeasonalStageInExpectedReviewDates));

            Assert.That(r7OtherLifecycleStage.IsFailure, Is.True);
            Assert.That(r7OtherLifecycleStage.Error, Is.EqualTo(CropSeasonErrors.InvalidSeasonalStageInExpectedReviewDates));

            Assert.That(r8OneTimeBefore.IsFailure, Is.True);
            Assert.That(r8OneTimeBefore.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));

            Assert.That(r8OneTimeAfter.IsFailure, Is.True);
            Assert.That(r8OneTimeAfter.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));

            Assert.That(r8ReviewBefore.IsFailure, Is.True);
            Assert.That(r8ReviewBefore.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));

            Assert.That(r8ReviewAfter.IsFailure, Is.True);
            Assert.That(r8ReviewAfter.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
        });
    }

    // UT-CSN-009
    [Test]
    public async Task ApplySeasonalCarePlanHandler_BoundaryPositiveInputs_SucceedWithPartialReviewsAndDateBounds()
    {
        var ownerA = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var zone1 = CreateZoneForOrchard(orchardA, "Zone 1");
        var varietyId = Guid.NewGuid();
        var startDate = new DateOnly(2026, 11, 15);
        var endDate = new DateOnly(2027, 5, 15);

        // Build recurring-only baseline
        (VarietyLifecycle Baseline, LifecycleStage LStage, SeasonalStage SStage1) CreateRecurringOnlyBaseline()
        {
            var (b, ls, ss1, _, _, _) = BuildCropSeasonBaseline(orchardA.Id, varietyId, includeInitialActions: false);
            ss1.AddCareAction("Watering", CareActionRecurrence.Recurring, 7, null);
            return (b, ls, ss1);
        }

        // (1) oneTimeDates = null on Recurring-only stage
        var (b1, ls1, ss1) = CreateRecurringOnlyBaseline();
        var seasonNullOt = CreateSeededCropSeason(zone1, b1, ls1, ss1, startDate, endDate);
        var repo1 = new FakeCropSeasonRepository();
        repo1.CropSeasons.Add(seasonNullOt);
        var resNullOt = await CreateApplyHandler(repo1, new FakeChangeHistoryRepository(), ownerA, "127.0.0.1")
            .Handle(new ApplySeasonalCarePlanCommand(seasonNullOt.Id, _validRowVersion, null, null), CancellationToken.None);

        // (2) oneTimeDates = {} on Recurring-only stage
        var (b2, ls2, ss2) = CreateRecurringOnlyBaseline();
        var seasonEmptyOt = CreateSeededCropSeason(zone1, b2, ls2, ss2, startDate, endDate);
        var repo2 = new FakeCropSeasonRepository();
        repo2.CropSeasons.Add(seasonEmptyOt);
        var resEmptyOt = await CreateApplyHandler(repo2, new FakeChangeHistoryRepository(), ownerA, "127.0.0.1")
            .Handle(new ApplySeasonalCarePlanCommand(seasonEmptyOt.Id, _validRowVersion, new Dictionary<Guid, DateOnly>(), null), CancellationToken.None);

        // (3) Partial expectedReviewDates + EndDate = null default StartDate.AddDays(30)
        var (b3, ls3, s3Stage1, s3Stage2, _, ot3) = BuildCropSeasonBaseline(orchardA.Id, varietyId);
        var seasonOpenEnd = CreateSeededCropSeason(zone1, b3, ls3, s3Stage1, startDate, endDate: null);
        var repo3 = new FakeCropSeasonRepository();
        repo3.CropSeasons.Add(seasonOpenEnd);
        var explicitStage1Review = startDate.AddDays(45);
        var resPartial = await CreateApplyHandler(repo3, new FakeChangeHistoryRepository(), ownerA, "127.0.0.1")
            .Handle(
                new ApplySeasonalCarePlanCommand(
                    seasonOpenEnd.Id,
                    _validRowVersion,
                    new Dictionary<Guid, DateOnly> { [ot3.Id] = startDate },
                    new Dictionary<Guid, DateOnly> { [s3Stage1.Id] = explicitStage1Review }),
                CancellationToken.None);

        // (4) Exact StartDate and EndDate boundaries
        var (b4, ls4, s4Stage1, s4Stage2, _, ot4) = BuildCropSeasonBaseline(orchardA.Id, varietyId);
        var seasonBounded = CreateSeededCropSeason(zone1, b4, ls4, s4Stage1, startDate, endDate);
        var repo4 = new FakeCropSeasonRepository();
        repo4.CropSeasons.Add(seasonBounded);
        var resBounded = await CreateApplyHandler(repo4, new FakeChangeHistoryRepository(), ownerA, "127.0.0.1")
            .Handle(
                new ApplySeasonalCarePlanCommand(
                    seasonBounded.Id,
                    _validRowVersion,
                    new Dictionary<Guid, DateOnly> { [ot4.Id] = endDate },
                    new Dictionary<Guid, DateOnly> { [s4Stage1.Id] = startDate, [s4Stage2.Id] = endDate }),
                CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(resNullOt.IsSuccess, Is.True);
            Assert.That(resEmptyOt.IsSuccess, Is.True);

            Assert.That(resPartial.IsSuccess, Is.True);
            Assert.That(seasonOpenEnd.Stages.First(s => s.SeasonalStageId == s3Stage1.Id).ExpectedReviewDate,
                Is.EqualTo(explicitStage1Review));
            Assert.That(seasonOpenEnd.Stages.First(s => s.SeasonalStageId == s3Stage2.Id).ExpectedReviewDate,
                Is.EqualTo(startDate.AddDays(30)));

            Assert.That(resBounded.IsSuccess, Is.True);
            Assert.That(seasonBounded.Stages.First(s => s.SeasonalStageId == s4Stage1.Id).ExpectedReviewDate,
                Is.EqualTo(startDate));
            Assert.That(seasonBounded.Stages.First(s => s.SeasonalStageId == s4Stage2.Id).ExpectedReviewDate,
                Is.EqualTo(endDate));
        });
    }

    // UT-CSN-010
    [Test]
    public void ApplySeasonalCarePlanValidator_EmptyAndWhitespaceRowVersion_ReturnOnlyRequired()
    {
        var validator = new ApplySeasonalCarePlanCommandValidator();
        string[] blankVersions = [string.Empty, "   "];

        foreach (var blank in blankVersions)
        {
            var res = validator.TestValidate(new ApplySeasonalCarePlanCommand(Guid.NewGuid(), blank));
            res.ShouldHaveValidationErrorFor(x => x.RowVersion)
                .WithErrorCode(CropSeasonValidationCodes.RowVersionRequired);
            Assert.That(res.Errors.Select(e => e.ErrorCode), Does.Not.Contain(CropSeasonValidationCodes.RowVersionInvalidFormat));
        }
    }

    // UT-CSN-011
    [Test]
    public async Task GetCropSeasonDetailHandler_PreAndPostApplyOwnedSeasons_ReturnDtosAndForwardOwner()
    {
        var ownerA = Guid.NewGuid();
        var orchardAId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var lStageId = Guid.NewGuid();
        var baselineId = Guid.NewGuid();
        var initialSeasonalId = Guid.NewGuid();

        var preApplyDto = new CropSeasonDetailResponse
        {
            Id = Guid.NewGuid(),
            MemberOrchardId = orchardAId,
            ZoneId = zoneId,
            ZoneName = "Zone 1",
            VarietyId = varietyId,
            VarietyName = "Mango",
            SeasonName = "Pre-Apply Season",
            Status = "Active",
            StartDate = new DateOnly(2026, 11, 15),
            EndDate = null,
            CurrentLifecycleStageId = lStageId,
            CurrentLifecycleStageName = "Productive tree",
            BaselineLifecycleId = baselineId,
            BaselineLifecycleVersion = 1,
            InitialSeasonalStageId = initialSeasonalId,
            HasCarePlan = false,
            Stages = [],
            RowVersion = _validRowVersion
        };

        var postApplyDto = preApplyDto with
        {
            Id = Guid.NewGuid(),
            SeasonName = "Post-Apply Season",
            HasCarePlan = true,
            Stages =
            [
                new CropSeasonStageResponse
                {
                    StageId = Guid.NewGuid(),
                    StageName = "Flowering",
                    StageOrder = 1,
                    Status = "Active",
                    StartDate = new DateOnly(2026, 11, 15),
                    ExpectedReviewDate = new DateOnly(2026, 12, 15),
                    ExpectedCares =
                    [
                        new ExpectedCareResponse
                        {
                            ExpectedCareId = Guid.NewGuid(),
                            CareActionId = Guid.NewGuid(),
                            CareType = "Watering",
                            Recurrence = "Recurring",
                            ExpectedDate = new DateOnly(2026, 11, 15)
                        }
                    ]
                },
                new CropSeasonStageResponse
                {
                    StageId = Guid.NewGuid(),
                    StageName = "Fruit development",
                    StageOrder = 2,
                    Status = "NotStarted",
                    StartDate = null,
                    ExpectedReviewDate = new DateOnly(2027, 1, 15),
                    ExpectedCares = []
                }
            ]
        };

        var queries = new RecordingCropSeasonQueries();
        var handler = new GetCropSeasonDetailQueryHandler(queries, new FakeCurrentUser(ownerA));

        queries.DetailResponse = preApplyDto;
        var resPre = await handler.Handle(new GetCropSeasonDetailQuery(preApplyDto.Id), CancellationToken.None);

        Assert.That(resPre.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(resPre.Value, Is.SameAs(preApplyDto));
            Assert.That(resPre.Value.HasCarePlan, Is.False);
            Assert.That(resPre.Value.Stages, Is.Empty);
            Assert.That(resPre.Value.InitialSeasonalStageId, Is.EqualTo(initialSeasonalId));
            Assert.That(queries.LastGetByIdCropSeasonId, Is.EqualTo(preApplyDto.Id));
            Assert.That(queries.LastGetByIdOwnerId, Is.EqualTo(ownerA));
        });

        queries.DetailResponse = postApplyDto;
        var resPost = await handler.Handle(new GetCropSeasonDetailQuery(postApplyDto.Id), CancellationToken.None);

        Assert.That(resPost.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(resPost.Value, Is.SameAs(postApplyDto));
            Assert.That(resPost.Value.HasCarePlan, Is.True);
            Assert.That(resPost.Value.Stages, Has.Count.EqualTo(2));
            Assert.That(resPost.Value.Stages[0].ExpectedCares, Has.Count.EqualTo(1));
            Assert.That(queries.LastGetByIdCropSeasonId, Is.EqualTo(postApplyDto.Id));
            Assert.That(queries.LastGetByIdOwnerId, Is.EqualTo(ownerA));
        });
    }

    // UT-CSN-012
    [Test]
    public async Task GetCropSeasonDetailHandler_MissingForeignOrEmptyId_ReturnsNotFoundAndForwardsOwner()
    {
        var ownerA = Guid.NewGuid();
        var missingOrForeignId = Guid.NewGuid();
        var queries = new RecordingCropSeasonQueries { DetailResponse = null };
        var handler = new GetCropSeasonDetailQueryHandler(queries, new FakeCurrentUser(ownerA));

        var resMissing = await handler.Handle(new GetCropSeasonDetailQuery(missingOrForeignId), CancellationToken.None);
        var missingCapturedId = queries.LastGetByIdCropSeasonId;
        var missingCapturedOwner = queries.LastGetByIdOwnerId;

        var resEmpty = await handler.Handle(new GetCropSeasonDetailQuery(Guid.Empty), CancellationToken.None);
        var emptyCapturedId = queries.LastGetByIdCropSeasonId;
        var emptyCapturedOwner = queries.LastGetByIdOwnerId;

        Assert.Multiple(() =>
        {
            Assert.That(resMissing.IsFailure, Is.True);
            Assert.That(resMissing.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(resMissing.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
            Assert.That(missingCapturedId, Is.EqualTo(missingOrForeignId));
            Assert.That(missingCapturedOwner, Is.EqualTo(ownerA));

            Assert.That(resEmpty.IsFailure, Is.True);
            Assert.That(resEmpty.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(resEmpty.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
            Assert.That(emptyCapturedId, Is.EqualTo(Guid.Empty));
            Assert.That(emptyCapturedOwner, Is.EqualTo(ownerA));
        });
    }

    // UT-CSN-013
    [Test]
    public async Task GetCropSeasonsPagedHandler_OwnedOrchard_ForwardsFiltersAndReturnsConfiguredPage()
    {
        var ownerA = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var zoneId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchardA);

        var expectedPage = new PaginatedList<CropSeasonSummaryResponse>(
            [
                new CropSeasonSummaryResponse
                {
                    Id = Guid.NewGuid(),
                    SeasonName = "Spring Mango",
                    ZoneId = zoneId,
                    ZoneName = "Zone 1",
                    VarietyName = "Mango",
                    Status = "Active",
                    StartDate = new DateOnly(2026, 11, 15),
                    EndDate = null,
                    HasCarePlan = true,
                    ActiveStageName = "Flowering",
                    RowVersion = _validRowVersion
                }
            ],
            count: 3,
            pageNumber: 1,
            pageSize: 10);

        var queries = new RecordingCropSeasonQueries { PagedResponse = expectedPage };
        var handler = new GetCropSeasonsPagedQueryHandler(queries, new FakeOrchardQueries { OwnershipOrchards = orchardRepo.Orchards }, new FakeCurrentUser(ownerA));

        var query = new GetCropSeasonsPagedQuery(orchardA.Id, zoneId, varietyId, "Active", PageNumber: 1, PageSize: 10);
        var result = await handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.SameAs(expectedPage));
            Assert.That(result.Value.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(queries.GetPagedCallCount, Is.EqualTo(1));
            Assert.That(queries.LastPagedOwnerId, Is.EqualTo(ownerA));
            Assert.That(queries.LastPagedQuery, Is.EqualTo(query));
        });
    }

    // UT-CSN-014
    [Test]
    public async Task GetCropSeasonsPagedHandler_MissingOrForeignOrchard_ReturnsNotFoundWithoutQuerying()
    {
        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var orchardB = MemberOrchard.Create("Orchard B", "Addr", ownerId: ownerB);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchardB);
        var queries = new RecordingCropSeasonQueries();
        var handler = new GetCropSeasonsPagedQueryHandler(queries, new FakeOrchardQueries { OwnershipOrchards = orchardRepo.Orchards }, new FakeCurrentUser(ownerA));

        var missingRes = await handler.Handle(
            new GetCropSeasonsPagedQuery(Guid.NewGuid(), PageNumber: 1, PageSize: 10), CancellationToken.None);
        var foreignRes = await handler.Handle(
            new GetCropSeasonsPagedQuery(orchardB.Id, PageNumber: 1, PageSize: 10), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(missingRes.IsFailure, Is.True);
            Assert.That(missingRes.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(missingRes.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));

            Assert.That(foreignRes.IsFailure, Is.True);
            Assert.That(foreignRes.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(foreignRes.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));

            Assert.That(queries.GetPagedCallCount, Is.Zero);
        });
    }

    // UT-CSN-015
    [Test]
    public void GetCropSeasonsPagedValidator_WhitespaceStatusAndPageSizeBounds_PassValidation()
    {
        var validator = new GetCropSeasonsPagedQueryValidator();

        validator.TestValidate(new GetCropSeasonsPagedQuery(Guid.NewGuid(), Status: "   ", PageNumber: 1, PageSize: 10))
            .ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new GetCropSeasonsPagedQuery(Guid.NewGuid(), PageNumber: 1, PageSize: 1))
            .ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new GetCropSeasonsPagedQuery(Guid.NewGuid(), PageNumber: 1, PageSize: 100))
            .ShouldNotHaveAnyValidationErrors();
    }
}
