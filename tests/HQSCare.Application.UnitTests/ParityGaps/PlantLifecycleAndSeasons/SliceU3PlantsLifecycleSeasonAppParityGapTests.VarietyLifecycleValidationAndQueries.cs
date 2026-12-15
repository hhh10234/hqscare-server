using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleByVariety;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleDetail;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecyclesPaged;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleVersions;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Application.UnitTests.Features.VarietyLifecycles;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using HQSCare.Application.Features.VarietyLifecycles.Validation;

namespace HQSCare.Application.UnitTests.ParityGaps;

public sealed partial class SliceU3PlantsLifecycleSeasonAppParityGapTests
{
    // UT-VLC-009
    [Test]
    public void UpdateVarietyLifecycleValidator_RowVersionWhitespaceAndValidFormat_ValidateCorrectly()
    {
        var validator = new UpdateVarietyLifecycleCommandValidator();

        foreach (var missing in _nullEmptyWhitespaceValues)
        {
            var res = validator.TestValidate(BuildTwoStageUpdateCommand(rowVersion: missing));
            res.ShouldHaveValidationErrorFor(x => x.RowVersion)
                .WithErrorCode(VarietyLifecycleValidationCodes.RowVersionRequired);
            Assert.That(res.Errors.Select(e => e.ErrorCode), Does.Not.Contain(VarietyLifecycleValidationCodes.RowVersionInvalid));
        }

        foreach (var malformed in _invalidRowVersionFormatInputs)
        {
            var res = validator.TestValidate(BuildTwoStageUpdateCommand(rowVersion: malformed));
            res.ShouldHaveValidationErrorFor(x => x.RowVersion)
                .WithErrorCode(VarietyLifecycleValidationCodes.RowVersionInvalid);
        }

        var validRes = validator.TestValidate(BuildTwoStageUpdateCommand(rowVersion: _validRowVersion));
        validRes.ShouldNotHaveAnyValidationErrors();
    }

    // UT-VLC-011
    [Test]
    public void VarietyLifecycleValidators_TwoStageNullAndDuplicateChecks_ReportIndexedPaths()
    {
        var createValidator = new CreateVarietyLifecycleCommandValidator();
        var updateValidator = new UpdateVarietyLifecycleCommandValidator();

        var dupRootStages = BuildTwoStageMangoStages();
        dupRootStages[1] = dupRootStages[1] with { StageOrder = 30 };

        var dupSeasonalStages = BuildTwoStageMangoStages();
        dupSeasonalStages[0] = dupSeasonalStages[0] with
        {
            SeasonalStages =
            [
                dupSeasonalStages[0].SeasonalStages![0] with { StageOrder = 10 },
                dupSeasonalStages[0].SeasonalStages![1] with { StageOrder = 10 }
            ]
        };

        var nullSeasonalElementStages = BuildTwoStageMangoStages();
        nullSeasonalElementStages[0] = nullSeasonalElementStages[0] with { SeasonalStages = [null!] };

        var nullCareActionsStages = BuildTwoStageMangoStages();
        nullCareActionsStages[0] = nullCareActionsStages[0] with
        {
            SeasonalStages =
            [
                nullCareActionsStages[0].SeasonalStages![0],
                nullCareActionsStages[0].SeasonalStages![1] with { CareActions = null }
            ]
        };

        var nullCareActionElementStages = BuildTwoStageMangoStages();
        nullCareActionElementStages[0] = nullCareActionElementStages[0] with
        {
            SeasonalStages =
            [
                nullCareActionElementStages[0].SeasonalStages![0],
                nullCareActionElementStages[0].SeasonalStages![1] with { CareActions = [null!] }
            ]
        };

        var r1 = createValidator.TestValidate(BuildTwoStageCreateCommand(stages: dupRootStages));
        var r1u = updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: dupRootStages));
        var r2 = createValidator.TestValidate(BuildTwoStageCreateCommand(stages: dupSeasonalStages));
        var r3 = createValidator.TestValidate(BuildTwoStageCreateCommand(stages: [null!]));
        var r4 = createValidator.TestValidate(BuildTwoStageCreateCommand(stages: nullSeasonalElementStages));
        var r5 = createValidator.TestValidate(BuildTwoStageCreateCommand(stages: nullCareActionsStages));
        var r6 = createValidator.TestValidate(BuildTwoStageCreateCommand(stages: nullCareActionElementStages));

        Assert.Multiple(() =>
        {
            r1.ShouldHaveValidationErrorFor(x => x.Stages).WithErrorCode(VarietyLifecycleValidationCodes.StageOrderDuplicate);
            r1u.ShouldHaveValidationErrorFor(x => x.Stages).WithErrorCode(VarietyLifecycleValidationCodes.StageOrderDuplicate);
            r2.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages").WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageOrderDuplicate);
            r3.ShouldHaveValidationErrorFor(x => x.Stages).WithErrorCode(VarietyLifecycleValidationCodes.StagesElementRequired);
            r4.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages").WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesElementRequired);
            r5.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions").WithErrorCode(VarietyLifecycleValidationCodes.CareActionsNotNull);
            r6.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions").WithErrorCode(VarietyLifecycleValidationCodes.CareActionsElementRequired);
        });
    }

    // UT-VLC-012
    [Test]
    public void CreateVarietyLifecycleValidator_TwoLevelOrderAndNameBoundaries_ValidateLimitsAndGappedOrders()
    {
        var validator = new CreateVarietyLifecycleCommandValidator();

        foreach (var order in _nonPositiveStageOrders)
        {
            var badRoot = BuildTwoStageMangoStages();
            badRoot[0] = badRoot[0] with { StageOrder = order };
            validator.TestValidate(BuildTwoStageCreateCommand(stages: badRoot))
                .ShouldHaveValidationErrorFor("Stages[0].StageOrder")
                .WithErrorCode(VarietyLifecycleValidationCodes.StageOrderInvalid);

            var badSeasonal = BuildTwoStageMangoStages();
            badSeasonal[0] = badSeasonal[0] with
            {
                SeasonalStages = [badSeasonal[0].SeasonalStages![0], badSeasonal[0].SeasonalStages![1] with { StageOrder = order }]
            };
            validator.TestValidate(BuildTwoStageCreateCommand(stages: badSeasonal))
                .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].StageOrder")
                .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageOrderInvalid);
        }

        var blankRootName = BuildTwoStageMangoStages();
        blankRootName[0] = blankRootName[0] with { StageName = "   " };
        validator.TestValidate(BuildTwoStageCreateCommand(stages: blankRootName))
            .ShouldHaveValidationErrorFor("Stages[0].StageName")
            .WithErrorCode(VarietyLifecycleValidationCodes.StageNameRequired);

        var blankSeasonalName = BuildTwoStageMangoStages();
        blankSeasonalName[0] = blankSeasonalName[0] with
        {
            SeasonalStages = [blankSeasonalName[0].SeasonalStages![0], blankSeasonalName[0].SeasonalStages![1] with { StageName = "   " }]
        };
        validator.TestValidate(BuildTwoStageCreateCommand(stages: blankSeasonalName))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].StageName")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageNameRequired);

        var longRootName = BuildTwoStageMangoStages();
        longRootName[0] = longRootName[0] with { StageName = new string('A', 101) };
        validator.TestValidate(BuildTwoStageCreateCommand(stages: longRootName))
            .ShouldHaveValidationErrorFor("Stages[0].StageName")
            .WithErrorCode(VarietyLifecycleValidationCodes.StageNameTooLong);

        var longSeasonalName = BuildTwoStageMangoStages();
        longSeasonalName[0] = longSeasonalName[0] with
        {
            SeasonalStages = [longSeasonalName[0].SeasonalStages![0], longSeasonalName[0].SeasonalStages![1] with { StageName = new string('A', 101) }]
        };
        validator.TestValidate(BuildTwoStageCreateCommand(stages: longSeasonalName))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].StageName")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageNameTooLong);

        var validBoundaryStages = BuildTwoStageMangoStages();
        validBoundaryStages[0] = validBoundaryStages[0] with
        {
            StageName = new string('A', 100),
            SeasonalStages =
            [
                validBoundaryStages[0].SeasonalStages![0],
                validBoundaryStages[0].SeasonalStages![1] with { StageName = new string('A', 100) }
            ]
        };
        validator.TestValidate(BuildTwoStageCreateCommand(stages: validBoundaryStages))
            .ShouldNotHaveAnyValidationErrors();
    }

    // UT-VLC-013
    [Test]
    public void CreateVarietyLifecycleValidator_MixedEmptyCollections_PassesWhileGlobalEmptyAndNullFail()
    {
        var validator = new CreateVarietyLifecycleCommandValidator();

        var allEmptyStages = BuildTwoStageMangoStages();
        allEmptyStages[0] = allEmptyStages[0] with { SeasonalStages = [] };
        allEmptyStages[1] = allEmptyStages[1] with { SeasonalStages = [] };
        validator.TestValidate(BuildTwoStageCreateCommand(stages: allEmptyStages))
            .ShouldHaveValidationErrorFor(x => x.Stages)
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesRequired);

        var nullSeasonalStages = BuildTwoStageMangoStages();
        nullSeasonalStages[0] = nullSeasonalStages[0] with { SeasonalStages = null };
        validator.TestValidate(BuildTwoStageCreateCommand(stages: nullSeasonalStages))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesNotNull);

        // Mixed-empty: Young tree has SeasonalStages = [] and Harvest has CareActions = [] while Vegetative has actions
        validator.TestValidate(BuildTwoStageCreateCommand(stages: BuildTwoStageMangoStages()))
            .ShouldNotHaveAnyValidationErrors();
    }

    // UT-VLC-014
    [Test]
    public void CreateVarietyLifecycleValidator_RecurrenceRules_ValidatesNullNegativeAndPositiveControls()
    {
        var validator = new CreateVarietyLifecycleCommandValidator();

        var nullIntervalStages = MutateCareActionZero(a => a with { CycleIntervalDays = null, Milestone = null });
        validator.TestValidate(BuildTwoStageCreateCommand(stages: nullIntervalStages))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0]")
            .WithErrorCode(VarietyLifecycleValidationCodes.RecurringRuleInvalid);

        var negativeIntervalStages = MutateCareActionZero(a => a with { CycleIntervalDays = -1, Milestone = null });
        validator.TestValidate(BuildTwoStageCreateCommand(stages: negativeIntervalStages))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0]")
            .WithErrorCode(VarietyLifecycleValidationCodes.RecurringRuleInvalid);

        var validRecurringOneDay = MutateCareActionZero(a => a with { CycleIntervalDays = 1, Milestone = null });
        validator.TestValidate(BuildTwoStageCreateCommand(stages: validRecurringOneDay))
            .ShouldNotHaveAnyValidationErrors();

        var validOneTime150 = MutateCareActionZero(a => a with
        {
            Recurrence = "OneTime",
            CycleIntervalDays = null,
            Milestone = new string('M', 150)
        });
        validator.TestValidate(BuildTwoStageCreateCommand(stages: validOneTime150))
            .ShouldNotHaveAnyValidationErrors();
    }

    // UT-VLC-015
    [Test]
    public void CreateVarietyLifecycleValidator_DefaultQuantityZeroAndValidPositiveBounds_ValidateWithoutRounding()
    {
        var validator = new CreateVarietyLifecycleCommandValidator();

        var zeroStages = MutateCareActionZero(a => a with { DefaultQuantity = 0m });
        validator.TestValidate(BuildTwoStageCreateCommand(stages: zeroStages))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].DefaultQuantity")
            .WithErrorCode(VarietyLifecycleValidationCodes.DefaultQuantityInvalid);

        foreach (var validQty in _validQuantityValues)
        {
            var validStages = MutateCareActionZero(a => a with { DefaultQuantity = validQty });
            validator.TestValidate(BuildTwoStageCreateCommand(stages: validStages))
                .ShouldNotHaveAnyValidationErrors();
        }
    }

    // UT-VLC-016
    [Test]
    public async Task VarietyLifecycleQueriesAndUpdateReason_ForwardActorFiltersAndNormalizeReason()
    {
        var ownerId = Guid.NewGuid();
        var lifecycleId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var queries = new RecordingVarietyLifecycleQueries();

        var detailDto = new VarietyLifecycleDetailResponse(() => _validRowVersion)
        {
            Id = lifecycleId,
            VarietyId = varietyId,
            VarietyName = "Mango",
            FruitTypeName = "Fruit",
            Version = 2,
            EffectiveDate = new DateOnly(2026, 6, 1),
            IsCurrent = true,
            Stages = []
        };
        queries.DetailByIdResult = detailDto;
        queries.CurrentByVarietyResult = detailDto;
        IReadOnlyList<VarietyLifecycleVersionResponse> versionsList =
        [
            new VarietyLifecycleVersionResponse { Id = lifecycleId, Version = 2, EffectiveDate = new DateOnly(2026, 6, 1), IsCurrent = true, CreatedAt = _vlcUtcNow },
            new VarietyLifecycleVersionResponse { Id = Guid.NewGuid(), Version = 1, EffectiveDate = new DateOnly(2026, 1, 1), IsCurrent = false, CreatedAt = _vlcUtcNow.AddMonths(-5) }
        ];
        queries.VersionsResult = versionsList;
        var summaryPage = new PaginatedList<VarietyLifecycleSummaryResponse>(
            [
                new VarietyLifecycleSummaryResponse
                {
                    Id = lifecycleId,
                    VarietyId = varietyId,
                    VarietyName = "Mango",
                    FruitTypeName = "Fruit",
                    CurrentVersion = 2,
                    EffectiveDate = new DateOnly(2026, 6, 1),
                    StageCount = 2,
                    RowVersion = _validRowVersion
                }
            ],
            1, 1, 20);
        queries.PagedSummaryResult = summaryPage;

        var user = new FakeCurrentUser(ownerId);
        var detailFound = await new GetVarietyLifecycleDetailQueryHandler(queries, user).Handle(
            new GetVarietyLifecycleDetailQuery(lifecycleId), CancellationToken.None);
        var byVarietyFound = await new GetVarietyLifecycleByVarietyQueryHandler(queries, user).Handle(
            new GetVarietyLifecycleByVarietyQuery(varietyId), CancellationToken.None);
        var versionsFound = await new GetVarietyLifecycleVersionsQueryHandler(queries, user).Handle(
            new GetVarietyLifecycleVersionsQuery(lifecycleId), CancellationToken.None);
        var pagedFound = await new GetVarietyLifecyclesPagedQueryHandler(queries, user).Handle(
            new GetVarietyLifecyclesPagedQuery(varietyId, PageNumber: 1, PageSize: 20), CancellationToken.None);

        queries.DetailByIdResult = null;
        queries.CurrentByVarietyResult = null;
        queries.VersionsResult = null;
        var detailNull = await new GetVarietyLifecycleDetailQueryHandler(queries, user).Handle(
            new GetVarietyLifecycleDetailQuery(lifecycleId), CancellationToken.None);
        var byVarietyNull = await new GetVarietyLifecycleByVarietyQueryHandler(queries, user).Handle(
            new GetVarietyLifecycleByVarietyQuery(varietyId), CancellationToken.None);
        var versionsNull = await new GetVarietyLifecycleVersionsQueryHandler(queries, user).Handle(
            new GetVarietyLifecycleVersionsQuery(lifecycleId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(detailFound.IsSuccess, Is.True);
            Assert.That(detailFound.Value, Is.SameAs(detailDto));
            Assert.That(queries.LastDetailOwnerId, Is.EqualTo(ownerId));
            Assert.That(queries.LastDetailId, Is.EqualTo(lifecycleId));

            Assert.That(byVarietyFound.IsSuccess, Is.True);
            Assert.That(byVarietyFound.Value, Is.SameAs(detailDto));
            Assert.That(queries.LastByVarietyOwnerId, Is.EqualTo(ownerId));
            Assert.That(queries.LastByVarietyId, Is.EqualTo(varietyId));

            Assert.That(versionsFound.IsSuccess, Is.True);
            Assert.That(versionsFound.Value, Is.SameAs(versionsList));
            Assert.That(queries.LastVersionsOwnerId, Is.EqualTo(ownerId));
            Assert.That(queries.LastVersionsId, Is.EqualTo(lifecycleId));

            Assert.That(pagedFound.IsSuccess, Is.True);
            Assert.That(pagedFound.Value, Is.SameAs(summaryPage));
            Assert.That(queries.LastPagedOwnerId, Is.EqualTo(ownerId));
            Assert.That(queries.LastPagedVarietyId, Is.EqualTo(varietyId));
            Assert.That(queries.LastPagedPageNumber, Is.EqualTo(1));
            Assert.That(queries.LastPagedPageSize, Is.EqualTo(20));

            Assert.That(detailNull.IsFailure, Is.True);
            Assert.That(detailNull.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(detailNull.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));

            Assert.That(byVarietyNull.IsFailure, Is.True);
            Assert.That(byVarietyNull.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(byVarietyNull.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));

            Assert.That(versionsNull.IsFailure, Is.True);
            Assert.That(versionsNull.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(versionsNull.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));
        });

        // Query validators
        new GetVarietyLifecycleDetailQueryValidator()
            .TestValidate(new GetVarietyLifecycleDetailQuery(Guid.Empty))
            .ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);
        new GetVarietyLifecycleVersionsQueryValidator()
            .TestValidate(new GetVarietyLifecycleVersionsQuery(Guid.Empty))
            .ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);
        new GetVarietyLifecycleByVarietyQueryValidator()
            .TestValidate(new GetVarietyLifecycleByVarietyQuery(Guid.Empty))
            .ShouldHaveValidationErrorFor(x => x.VarietyId)
            .WithErrorCode(VarietyLifecycleValidationCodes.VarietyIdRequired);

        var pagedValidator = DefaultPaginatedQueryValidator.Instance;
        pagedValidator.TestValidate(new GetVarietyLifecyclesPagedQuery(null, PageNumber: 0, PageSize: 20))
            .ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
        pagedValidator.TestValidate(new GetVarietyLifecyclesPagedQuery(null, PageNumber: 1, PageSize: 0))
            .ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
        pagedValidator.TestValidate(new GetVarietyLifecyclesPagedQuery(null, PageNumber: 1, PageSize: 101))
            .ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);

        // Reason validation + handler normalization on Update
        var updateValidator = new UpdateVarietyLifecycleCommandValidator();
        var exact500 = new string('R', 500);
        (string? Reason, string? ChangeSummary, string? ExpectedAudit)[] reasonCases =
        [
            (null, null, null),
            ("   ", "   ", null),
            (null, "  Annual revision summary  ", "Annual revision summary"),
            ("  Improve care  ", "Annual revision summary", "Improve care"),
            (exact500, null, exact500)
        ];

        var inputProduct = InputProduct.Create("Organic Fertilizer", "Fertilizer", "Bag 25kg");
        foreach (var (inputReason, changeSummary, expectedAuditReason) in reasonCases)
        {
            var orchard = MemberOrchard.Create("Orchard R", "Addr", ownerId: ownerId);
            var v1 = VarietyLifecycle.CreatePublished(
                varietyId, "VG-MANGO", "Mango VietGAP Protocol", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1),
                ownerId, "Cooperative Representative", "Chief Agronomist", "VG-CERT-001", _vlcUtcNow,
                changeSummary: "Updated protocol revision").Value;
            SetRowVersion(v1, _validRowVersionBytes);
            var orchardRepo = new FakeMemberOrchardRepository();
            orchardRepo.Orchards.Add(orchard);
            var lifecycleRepo = new FakeVarietyLifecycleRepository();
            lifecycleRepo.Lifecycles.Add(v1);
            var varietyQueries = new FakeVarietyQueries();
            varietyQueries.Varieties[varietyId] = ActiveVariety(varietyId);
            var inputProductRepo = new FakeInputProductRepository();
            inputProductRepo.Products.Add(inputProduct);
            var historyRepo = new FakeChangeHistoryRepository();

            var updateHandler = new UpdateVarietyLifecycleCommandHandler(
                orchardRepo, lifecycleRepo, new FakeProtocolAdoptionRepository(), varietyQueries,
                inputProductRepo, new FakeLifecycleUserRepository(), new FakeLifecycleNotificationRepository(), historyRepo,
                new FakeCurrentUser(ownerId, roles: [Roles.CooperativeRepresentative]), new FakeClientIpProvider("127.0.0.1"), new FakeTimeProvider(_vlcUtcNow));

            var command = BuildTwoStageUpdateCommand(v1.Id, reason: inputReason, stages: BuildTwoStageMangoStages(inputProduct.Id))
                with { ChangeSummary = changeSummary };
            updateValidator.TestValidate(command).ShouldNotHaveAnyValidationErrors();
            var updateResult = await updateHandler.Handle(command, CancellationToken.None);

            Assert.That(updateResult.IsSuccess, Is.True);
            Assert.That(historyRepo.Entries.Single().Reason, Is.EqualTo(expectedAuditReason));
        }

        updateValidator.TestValidate(BuildTwoStageUpdateCommand(reason: new string('R', 501), stages: BuildTwoStageMangoStages(inputProduct.Id)))
            .ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(VarietyLifecycleValidationCodes.ReasonTooLong);
    }

    // UT-VLC-017
    [Test]
    public void UpdateVarietyLifecycleValidator_NestedNullCollectionsAndElements_ReportExactPaths()
    {
        var validator = new UpdateVarietyLifecycleCommandValidator();

        // B-02.1-U: Stages = [null]
        validator.TestValidate(BuildTwoStageUpdateCommand(stages: [null!]))
            .ShouldHaveValidationErrorFor(x => x.Stages)
            .WithErrorCode(VarietyLifecycleValidationCodes.StagesElementRequired);

        // B-02.3-U: Stages[0].SeasonalStages = null
        var sNullSeasonal = BuildTwoStageMangoStages();
        sNullSeasonal[0] = sNullSeasonal[0] with { SeasonalStages = null };
        validator.TestValidate(BuildTwoStageUpdateCommand(stages: sNullSeasonal))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesNotNull);

        // B-02.4-U: Stages[0].SeasonalStages = [null]
        var sNullSeasonalElem = BuildTwoStageMangoStages();
        sNullSeasonalElem[0] = sNullSeasonalElem[0] with { SeasonalStages = [null!] };
        validator.TestValidate(BuildTwoStageUpdateCommand(stages: sNullSeasonalElem))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesElementRequired);

        // B-02.6-U: Stages[0].SeasonalStages[1].CareActions = null
        var sNullActions = BuildTwoStageMangoStages();
        sNullActions[0] = sNullActions[0] with
        {
            SeasonalStages = [sNullActions[0].SeasonalStages![0], sNullActions[0].SeasonalStages![1] with { CareActions = null }]
        };
        validator.TestValidate(BuildTwoStageUpdateCommand(stages: sNullActions))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions")
            .WithErrorCode(VarietyLifecycleValidationCodes.CareActionsNotNull);

        // B-02.7-U: Stages[0].SeasonalStages[1].CareActions = [null]
        var sNullActionElem = BuildTwoStageMangoStages();
        sNullActionElem[0] = sNullActionElem[0] with
        {
            SeasonalStages = [sNullActionElem[0].SeasonalStages![0], sNullActionElem[0].SeasonalStages![1] with { CareActions = [null!] }]
        };
        validator.TestValidate(BuildTwoStageUpdateCommand(stages: sNullActionElem))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions")
            .WithErrorCode(VarietyLifecycleValidationCodes.CareActionsElementRequired);
    }

    // UT-VLC-018
    [Test]
    public void VarietyLifecycleValidators_StageOrderAndCrossParentParity_MatchAll11LedgerVariants()
    {
        var createValidator = new CreateVarietyLifecycleCommandValidator();
        var updateValidator = new UpdateVarietyLifecycleCommandValidator();

        // B-03.2-P & B-03.2-U: Stages[0].StageOrder = null
        var rootNullOrder = BuildTwoStageMangoStages();
        rootNullOrder[0] = rootNullOrder[0] with { StageOrder = null };
        createValidator.TestValidate(BuildTwoStageCreateCommand(stages: rootNullOrder))
            .ShouldHaveValidationErrorFor("Stages[0].StageOrder")
            .WithErrorCode(VarietyLifecycleValidationCodes.StageOrderInvalid);
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: rootNullOrder))
            .ShouldHaveValidationErrorFor("Stages[0].StageOrder")
            .WithErrorCode(VarietyLifecycleValidationCodes.StageOrderInvalid);

        // B-03.3-U & B-03.4-U: Update Stages[0].StageOrder = 0, -1
        foreach (var invalidOrder in _nonPositiveStageOrders)
        {
            var rootBadOrder = BuildTwoStageMangoStages();
            rootBadOrder[0] = rootBadOrder[0] with { StageOrder = invalidOrder };
            updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: rootBadOrder))
                .ShouldHaveValidationErrorFor("Stages[0].StageOrder")
                .WithErrorCode(VarietyLifecycleValidationCodes.StageOrderInvalid);
        }

        // B-03.6-P & B-03.6-U: Stages[0].SeasonalStages[1].StageOrder = null
        var seasonalNullOrder = BuildTwoStageMangoStages();
        seasonalNullOrder[0] = seasonalNullOrder[0] with
        {
            SeasonalStages = [seasonalNullOrder[0].SeasonalStages![0], seasonalNullOrder[0].SeasonalStages![1] with { StageOrder = null }]
        };
        createValidator.TestValidate(BuildTwoStageCreateCommand(stages: seasonalNullOrder))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].StageOrder")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageOrderInvalid);
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: seasonalNullOrder))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].StageOrder")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageOrderInvalid);

        // B-03.7-U & B-03.8-U: Update Stages[0].SeasonalStages[1].StageOrder = 0, -1
        foreach (var invalidOrder in _nonPositiveStageOrders)
        {
            var seasonalBadOrder = BuildTwoStageMangoStages();
            seasonalBadOrder[0] = seasonalBadOrder[0] with
            {
                SeasonalStages = [seasonalBadOrder[0].SeasonalStages![0], seasonalBadOrder[0].SeasonalStages![1] with { StageOrder = invalidOrder }]
            };
            updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: seasonalBadOrder))
                .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].StageOrder")
                .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageOrderInvalid);
        }

        // B-03.10-U: Update duplicate seasonal orders 10, 10 inside Stages[0].SeasonalStages
        var dupSeasonal = BuildTwoStageMangoStages();
        dupSeasonal[0] = dupSeasonal[0] with
        {
            SeasonalStages =
            [
                dupSeasonal[0].SeasonalStages![0] with { StageOrder = 10 },
                dupSeasonal[0].SeasonalStages![1] with { StageOrder = 10 }
            ]
        };
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: dupSeasonal))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageOrderDuplicate);

        // B-03.11-P & B-03.11-U: Cross-parent positive controls (both parents have seasonal order 10)
        var crossParentStages = BuildTwoStageMangoStages();
        crossParentStages[1] = crossParentStages[1] with
        {
            SeasonalStages =
            [
                new CreateSeasonalStageInput { StageOrder = 10, StageName = "Seedling", CareActions = [] }
            ]
        };
        createValidator.TestValidate(BuildTwoStageCreateCommand(stages: crossParentStages)).ShouldNotHaveAnyValidationErrors();
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: crossParentStages)).ShouldNotHaveAnyValidationErrors();
    }

    // UT-VLC-019
    [Test]
    public void VarietyLifecycleValidators_TwoLevelStageNameParity_MatchAll14LedgerVariants()
    {
        var createValidator = new CreateVarietyLifecycleCommandValidator();
        var updateValidator = new UpdateVarietyLifecycleCommandValidator();

        // B-04.2-P/U, B-04.3-P/U, B-04.4-U (root StageName null, "", "   ")
        foreach (var blank in _nullEmptyWhitespaceValues)
        {
            var stages = BuildTwoStageMangoStages();
            stages[0] = stages[0] with { StageName = blank };

            if (blank is null || blank.Length == 0)
            {
                createValidator.TestValidate(BuildTwoStageCreateCommand(stages: stages))
                    .ShouldHaveValidationErrorFor("Stages[0].StageName")
                    .WithErrorCode(VarietyLifecycleValidationCodes.StageNameRequired);
            }

            updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: stages))
                .ShouldHaveValidationErrorFor("Stages[0].StageName")
                .WithErrorCode(VarietyLifecycleValidationCodes.StageNameRequired);
        }

        // B-04.5-U & B-04.6-U (Update root StageName 100 valid, 101 TooLong)
        var root100 = BuildTwoStageMangoStages();
        root100[0] = root100[0] with { StageName = new string('A', 100) };
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: root100)).ShouldNotHaveAnyValidationErrors();

        var root101 = BuildTwoStageMangoStages();
        root101[0] = root101[0] with { StageName = new string('A', 101) };
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: root101))
            .ShouldHaveValidationErrorFor("Stages[0].StageName")
            .WithErrorCode(VarietyLifecycleValidationCodes.StageNameTooLong);

        // B-04.8-P/U, B-04.9-P/U, B-04.10-U (seasonal StageName null, "", "   ")
        foreach (var blank in _nullEmptyWhitespaceValues)
        {
            var stages = BuildTwoStageMangoStages();
            stages[0] = stages[0] with
            {
                SeasonalStages = [stages[0].SeasonalStages![0], stages[0].SeasonalStages![1] with { StageName = blank }]
            };

            if (blank is null || blank.Length == 0)
            {
                createValidator.TestValidate(BuildTwoStageCreateCommand(stages: stages))
                    .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].StageName")
                    .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageNameRequired);
            }

            updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: stages))
                .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].StageName")
                .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageNameRequired);
        }

        // B-04.11-U & B-04.12-U (Update seasonal StageName 100 valid, 101 TooLong)
        var seasonal100 = BuildTwoStageMangoStages();
        seasonal100[0] = seasonal100[0] with
        {
            SeasonalStages = [seasonal100[0].SeasonalStages![0], seasonal100[0].SeasonalStages![1] with { StageName = new string('A', 100) }]
        };
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: seasonal100)).ShouldNotHaveAnyValidationErrors();

        var seasonal101 = BuildTwoStageMangoStages();
        seasonal101[0] = seasonal101[0] with
        {
            SeasonalStages = [seasonal101[0].SeasonalStages![0], seasonal101[0].SeasonalStages![1] with { StageName = new string('A', 101) }]
        };
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: seasonal101))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].StageName")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageNameTooLong);
    }

    // UT-VLC-020
    [Test]
    public void UpdateVarietyLifecycleValidator_GlobalEmptySeasonalStagesAndMixedEmptyControl_MatchLedger()
    {
        var validator = new UpdateVarietyLifecycleCommandValidator();

        // B-05.1-U: All lifecycle stages have SeasonalStages = []
        var allEmpty = BuildTwoStageMangoStages();
        allEmpty[0] = allEmpty[0] with { SeasonalStages = [] };
        allEmpty[1] = allEmpty[1] with { SeasonalStages = [] };
        validator.TestValidate(BuildTwoStageUpdateCommand(stages: allEmpty))
            .ShouldHaveValidationErrorFor(x => x.Stages)
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesRequired);

        // B-05.2-U: Mixed-empty valid control
        validator.TestValidate(BuildTwoStageUpdateCommand(stages: BuildTwoStageMangoStages()))
            .ShouldNotHaveAnyValidationErrors();
    }

    // UT-VLC-021
    [Test]
    public void VarietyLifecycleValidators_CareTypeAndRecurrenceParity_MatchAll17LedgerVariants()
    {
        var createValidator = new CreateVarietyLifecycleCommandValidator();
        var updateValidator = new UpdateVarietyLifecycleCommandValidator();

        // CareType null, "", "   " (6 variants: B-06.2-P/U, B-06.3-P/U, B-06.4-P/U)
        foreach (var blank in _nullEmptyWhitespaceValues)
        {
            var stages = MutateCareActionZero(a => a with { CareType = blank });
            createValidator.TestValidate(BuildTwoStageCreateCommand(stages: stages))
                .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].CareType")
                .WithErrorCode(VarietyLifecycleValidationCodes.CareTypeRequired);
            updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: stages))
                .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].CareType")
                .WithErrorCode(VarietyLifecycleValidationCodes.CareTypeRequired);
        }

        // CareType 100 'C' valid (B-06.5-P/U) & 101 'C' TooLong (B-06.6-P/U)
        var careType100 = MutateCareActionZero(a => a with { CareType = new string('C', 100) });
        createValidator.TestValidate(BuildTwoStageCreateCommand(stages: careType100)).ShouldNotHaveAnyValidationErrors();
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: careType100)).ShouldNotHaveAnyValidationErrors();

        var careType101 = MutateCareActionZero(a => a with { CareType = new string('C', 101) });
        createValidator.TestValidate(BuildTwoStageCreateCommand(stages: careType101))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].CareType")
            .WithErrorCode(VarietyLifecycleValidationCodes.CareTypeTooLong);
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: careType101))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].CareType")
            .WithErrorCode(VarietyLifecycleValidationCodes.CareTypeTooLong);

        // Recurrence null, "", "   " on Create & Update (6 variants: B-06.8-P/U..B-06.10-P/U)
        foreach (var blankRecurrence in _nullEmptyWhitespaceValues)
        {
            var stages = MutateCareActionZero(a => a with { Recurrence = blankRecurrence });
            var cRes = createValidator.TestValidate(BuildTwoStageCreateCommand(stages: stages));
            var uRes = updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: stages));

            Assert.Multiple(() =>
            {
                cRes.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].Recurrence")
                    .WithErrorCode(VarietyLifecycleValidationCodes.RecurrenceInvalid);
                Assert.That(cRes.Errors.Select(e => e.ErrorCode),
                    Does.Not.Contain(VarietyLifecycleValidationCodes.RecurringRuleInvalid)
                        .And.Not.Contain(VarietyLifecycleValidationCodes.OneTimeRuleInvalid));

                uRes.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].Recurrence")
                    .WithErrorCode(VarietyLifecycleValidationCodes.RecurrenceInvalid);
                Assert.That(uRes.Errors.Select(e => e.ErrorCode),
                    Does.Not.Contain(VarietyLifecycleValidationCodes.RecurringRuleInvalid)
                        .And.Not.Contain(VarietyLifecycleValidationCodes.OneTimeRuleInvalid));
            });
        }

        // B-06.11-U: Recurrence = "InvalidType" on Update
        var invalidTypeStages = MutateCareActionZero(a => a with { Recurrence = "InvalidType" });
        var invalidTypeResult = updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: invalidTypeStages));
        invalidTypeResult.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].Recurrence")
            .WithErrorCode(VarietyLifecycleValidationCodes.RecurrenceInvalid);
        Assert.That(invalidTypeResult.Errors.Select(e => e.ErrorCode),
            Does.Not.Contain(VarietyLifecycleValidationCodes.RecurringRuleInvalid)
                .And.Not.Contain(VarietyLifecycleValidationCodes.OneTimeRuleInvalid));
    }

    // UT-VLC-022
    [Test]
    public void UpdateVarietyLifecycleValidator_RecurringRuleParity_MatchAll5LedgerVariants()
    {
        var validator = new UpdateVarietyLifecycleCommandValidator();

        (int? Days, string? Milestone)[] invalidCases =
        [
            (null, null),       // B-07.2-U
            (0, null),          // B-07.3-U
            (-1, null),         // B-07.4-U
            (7, "Planting")     // B-07.5-U
        ];

        foreach (var (days, milestone) in invalidCases)
        {
            var stages = MutateCareActionZero(a => a with { CycleIntervalDays = days, Milestone = milestone });
            validator.TestValidate(BuildTwoStageUpdateCommand(stages: stages))
                .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0]")
                .WithErrorCode(VarietyLifecycleValidationCodes.RecurringRuleInvalid);
        }

        // B-07.6-U: CycleIntervalDays = 1, Milestone = null
        var validStages = MutateCareActionZero(a => a with { CycleIntervalDays = 1, Milestone = null });
        validator.TestValidate(BuildTwoStageUpdateCommand(stages: validStages)).ShouldNotHaveAnyValidationErrors();
    }

    // UT-VLC-023
    [Test]
    public void VarietyLifecycleValidators_OneTimeRuleParity_MatchAll8LedgerVariants()
    {
        var createValidator = new CreateVarietyLifecycleCommandValidator();
        var updateValidator = new UpdateVarietyLifecycleCommandValidator();

        // B-08.2-P/U (null), B-08.3-P/U ("")
        string?[] createAndUpdateInvalidMilestones = [null, string.Empty];
        foreach (var milestone in createAndUpdateInvalidMilestones)
        {
            var stages = MutateCareActionZero(a => a with { Recurrence = "OneTime", CycleIntervalDays = null, Milestone = milestone });
            createValidator.TestValidate(BuildTwoStageCreateCommand(stages: stages))
                .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0]")
                .WithErrorCode(VarietyLifecycleValidationCodes.OneTimeRuleInvalid);
            updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: stages))
                .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0]")
                .WithErrorCode(VarietyLifecycleValidationCodes.OneTimeRuleInvalid);
        }

        // B-08.4-U: Update Milestone = "   "
        var wsStages = MutateCareActionZero(a => a with { Recurrence = "OneTime", CycleIntervalDays = null, Milestone = "   " });
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: wsStages))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0]")
            .WithErrorCode(VarietyLifecycleValidationCodes.OneTimeRuleInvalid);

        // B-08.5-U: Update Milestone = 150 'M' valid
        var valid150Stages = MutateCareActionZero(a => a with { Recurrence = "OneTime", CycleIntervalDays = null, Milestone = new string('M', 150) });
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: valid150Stages)).ShouldNotHaveAnyValidationErrors();

        // B-08.6-U: Update Milestone = 151 'M'
        var invalid151Stages = MutateCareActionZero(a => a with { Recurrence = "OneTime", CycleIntervalDays = null, Milestone = new string('M', 151) });
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: invalid151Stages))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0]")
            .WithErrorCode(VarietyLifecycleValidationCodes.OneTimeRuleInvalid);

        // B-08.7-U: Update Milestone = "Day 14", CycleIntervalDays = 1
        var bothSetStages = MutateCareActionZero(a => a with { Recurrence = "OneTime", CycleIntervalDays = 1, Milestone = "Day 14" });
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: bothSetStages))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0]")
            .WithErrorCode(VarietyLifecycleValidationCodes.OneTimeRuleInvalid);
    }

    // UT-VLC-024
    [Test]
    public void UpdateVarietyLifecycleValidator_DefaultInputProductIdEmptyGuid_ReturnsInvalid()
    {
        var validator = new UpdateVarietyLifecycleCommandValidator();
        var stages = MutateCareActionZero(a => a with { DefaultInputProductId = Guid.Empty });

        validator.TestValidate(BuildTwoStageUpdateCommand(stages: stages))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].DefaultInputProductId")
            .WithErrorCode(VarietyLifecycleValidationCodes.DefaultInputProductIdInvalid);
    }

    // UT-VLC-025
    [Test]
    public void UpdateVarietyLifecycleValidator_DefaultQuantityDecimalBoundaries_MatchAll8LedgerVariants()
    {
        var validator = new UpdateVarietyLifecycleCommandValidator();

        foreach (var invalidQty in _invalidQuantityValues)
        {
            var stages = MutateCareActionZero(a => a with { DefaultQuantity = invalidQty });
            var res = validator.TestValidate(BuildTwoStageUpdateCommand(stages: stages));
            res.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].DefaultQuantity")
                .WithErrorCode(VarietyLifecycleValidationCodes.DefaultQuantityInvalid);
            Assert.That(res.Errors.Select(e => e.ErrorCode), Does.Not.Contain(VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision));
        }

        // B-10.6-U: 5 decimal places
        var scaleStages = MutateCareActionZero(a => a with { DefaultQuantity = 1.12345m });
        validator.TestValidate(BuildTwoStageUpdateCommand(stages: scaleStages))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].DefaultQuantity")
            .WithErrorCode(VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision);

        // B-10.7-U & B-10.8-U: valid 4-decimal boundary controls
        foreach (var validQty in _validQuantityValues)
        {
            var stages = MutateCareActionZero(a => a with { DefaultQuantity = validQty });
            validator.TestValidate(BuildTwoStageUpdateCommand(stages: stages)).ShouldNotHaveAnyValidationErrors();
        }
    }
}
