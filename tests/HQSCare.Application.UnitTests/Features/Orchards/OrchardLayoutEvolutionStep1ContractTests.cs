using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Commands.AutoGenerateZoneLayout;
using HQSCare.Application.Features.Orchards.Commands.ClearRowPlantPositions;
using HQSCare.Application.Features.Orchards.Commands.CopyLayoutFromVersion;
using HQSCare.Application.Features.Orchards.Commands.CreateOrchardLayoutVersion;
using HQSCare.Application.Features.Orchards.Commands.DeleteOrchardLayoutVersion;
using HQSCare.Application.Features.Orchards.Commands.DeletePlantPosition;
using HQSCare.Application.Features.Orchards.Commands.RelocateOrchard;
using HQSCare.Application.Features.Orchards.Commands.UpdateOrchardLayoutVersion;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Application.Features.Orchards.Queries.GetOrchardLayoutVersionById;
using HQSCare.Application.Features.Orchards.Queries.GetOrchardLayoutVersions;
using HQSCare.Application.Features.Orchards.Queries.PreviewAutoGenerateZoneLayout;
using NUnit.Framework;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public sealed class OrchardLayoutEvolutionStep1ContractTests
{
    [Test]
    public void Validators_WhenRequiredOrConditionalFieldsInvalid_ReturnExpectedValidationCodes()
    {
        var deletePosValidator = new DeletePlantPositionCommandValidator();
        var deletePosResult = deletePosValidator.Validate(new DeletePlantPositionCommand(Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty, string.Empty));

        var clearRowValidator = new ClearRowPlantPositionsCommandValidator();
        var clearRowResult = clearRowValidator.Validate(new ClearRowPlantPositionsCommand(Guid.Empty, Guid.Empty, Guid.Empty, "not-valid-rowversion"));

        var relocateValidator = new RelocateOrchardCommandValidator();
        var relocateResult = relocateValidator.Validate(new RelocateOrchardCommand(Guid.Empty, new PositionCoordinates(200, -100), string.Empty));

        var previewValidator = new PreviewAutoGenerateZoneLayoutQueryValidator();
        var previewResult = previewValidator.Validate(new PreviewAutoGenerateZoneLayoutQuery(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "ZoneEdgeIndex",
            null,
            null,
            "BySpacing",
            null,
            null,
            "BySpacing",
            null,
            null,
            -1.0,
            null,
            null));

        var autoGenValidator = new AutoGenerateZoneLayoutCommandValidator();
        var autoGenResult = autoGenValidator.Validate(new AutoGenerateZoneLayoutCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            string.Empty,
            null,
            null,
            string.Empty,
            null,
            null,
            string.Empty,
            null,
            null,
            1.5,
            null,
            null));

        var createVerValidator = new CreateOrchardLayoutVersionCommandValidator();
        var createVerResult = createVerValidator.Validate(new CreateOrchardLayoutVersionCommand(Guid.Empty, string.Empty, null, Guid.Empty));

        var getVerListValidator = new GetOrchardLayoutVersionsQueryValidator();
        var getVerListResult = getVerListValidator.Validate(new GetOrchardLayoutVersionsQuery(Guid.Empty, 0, 200, Guid.Empty, " "));

        var getVerValidator = new GetOrchardLayoutVersionByIdQueryValidator();
        var getVerResult = getVerValidator.Validate(new GetOrchardLayoutVersionByIdQuery(Guid.Empty, Guid.Empty));

        var updateVerValidator = new UpdateOrchardLayoutVersionCommandValidator();
        var updateVerResult = updateVerValidator.Validate(new UpdateOrchardLayoutVersionCommand(Guid.Empty, Guid.Empty, "bad\uFFFEname", new string('a', 1001)));

        var deleteVerValidator = new DeleteOrchardLayoutVersionCommandValidator();
        var deleteVerResult = deleteVerValidator.Validate(new DeleteOrchardLayoutVersionCommand(Guid.Empty, Guid.Empty));

        var copyVerValidator = new CopyLayoutFromVersionCommandValidator();
        var copyVerResult = copyVerValidator.Validate(new CopyLayoutFromVersionCommand(Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty, false, string.Empty));

        Assert.Multiple(() =>
        {
            Assert.That(deletePosResult.Errors.Select(e => e.ErrorCode), Is.SupersetOf((string[])[
                PlantPositionValidationCodes.OrchardIdRequired,
                PlantPositionValidationCodes.ZoneIdRequired,
                PlantPositionValidationCodes.RowIdRequired,
                PlantPositionValidationCodes.PositionIdRequired,
                PlantPositionValidationCodes.RowVersionRequired
            ]));

            Assert.That(clearRowResult.Errors.Select(e => e.ErrorCode), Is.SupersetOf((string[])[
                PlantPositionValidationCodes.OrchardIdRequired,
                PlantPositionValidationCodes.ZoneIdRequired,
                PlantPositionValidationCodes.RowIdRequired,
                PlantPositionValidationCodes.RowVersionInvalidFormat
            ]));

            Assert.That(relocateResult.Errors.Select(e => e.ErrorCode), Is.SupersetOf((string[])[
                OrchardValidationCodes.OrchardIdRequired,
                OrchardValidationCodes.TargetCenterLongitudeOutOfRange,
                OrchardValidationCodes.TargetCenterLatitudeOutOfRange,
                OrchardValidationCodes.BoundaryRowVersionRequired
            ]));

            Assert.That(previewResult.Errors.Select(e => e.ErrorCode), Is.SupersetOf((string[])[
                PlantingRowValidationCodes.ReferenceEdgeIndexRequired,
                PlantingRowValidationCodes.RowSpacingMetersRequired,
                PlantingRowValidationCodes.PlantSpacingMetersRequired,
                PlantingRowValidationCodes.BoundaryMarginMetersOutOfRange
            ]));

            Assert.That(autoGenResult.Errors.Select(e => e.ErrorCode), Is.SupersetOf((string[])[
                PlantingRowValidationCodes.DirectionModeRequired,
                PlantingRowValidationCodes.RowSizingModeRequired,
                PlantingRowValidationCodes.PositionSizingModeRequired,
                PlantingRowValidationCodes.ZoneRowVersionRequired
            ]));

            Assert.That(createVerResult.Errors.Select(e => e.ErrorCode), Is.SupersetOf((string[])[
                OrchardLayoutVersionValidationCodes.OrchardIdRequired,
                OrchardLayoutVersionValidationCodes.VersionNameRequired,
                OrchardLayoutVersionValidationCodes.CropSeasonIdInvalidValue
            ]));

            Assert.That(getVerListResult.Errors.Select(e => e.ErrorCode), Is.SupersetOf((string[])[
                OrchardLayoutVersionValidationCodes.OrchardIdRequired,
                CommonValidationCodes.PageNumberOutOfRange,
                CommonValidationCodes.PageSizeOutOfRange,
                OrchardLayoutVersionValidationCodes.CropSeasonIdInvalidValue,
                OrchardLayoutVersionValidationCodes.SourceTypeInvalidValue
            ]));

            Assert.That(getVerResult.Errors.Select(e => e.ErrorCode), Is.SupersetOf((string[])[
                OrchardLayoutVersionValidationCodes.OrchardIdRequired,
                OrchardLayoutVersionValidationCodes.VersionIdRequired
            ]));

            Assert.That(updateVerResult.Errors.Select(e => e.ErrorCode), Is.SupersetOf((string[])[
                OrchardLayoutVersionValidationCodes.OrchardIdRequired,
                OrchardLayoutVersionValidationCodes.VersionIdRequired,
                OrchardLayoutVersionValidationCodes.VersionNameInvalidUnicode,
                OrchardLayoutVersionValidationCodes.NotesTooLong
            ]));

            Assert.That(deleteVerResult.Errors.Select(e => e.ErrorCode), Is.SupersetOf((string[])[
                OrchardLayoutVersionValidationCodes.OrchardIdRequired,
                OrchardLayoutVersionValidationCodes.VersionIdRequired
            ]));

            Assert.That(copyVerResult.Errors.Select(e => e.ErrorCode), Is.SupersetOf((string[])[
                PlantingRowValidationCodes.OrchardIdRequired,
                PlantingRowValidationCodes.ZoneIdRequired,
                OrchardLayoutVersionValidationCodes.VersionIdRequired,
                OrchardLayoutVersionValidationCodes.SourceZoneIdRequired,
                PlantingRowValidationCodes.ZoneRowVersionRequired
            ]));
        });
    }
}
