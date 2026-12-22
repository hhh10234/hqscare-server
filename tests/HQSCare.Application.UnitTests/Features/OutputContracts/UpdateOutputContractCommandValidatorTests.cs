using FluentValidation.TestHelper;
using HQSCare.Application.Features.OutputContracts.Commands.UpdateOutputContract;
using NUnit.Framework;
using HQSCare.Application.Features.OutputContracts.Validation;

namespace HQSCare.Application.UnitTests.Features.OutputContracts;

// FE-02 AMENDMENT-v0.5 §6 (UC-088): request rules for amending an output contract.
[TestFixture]
public sealed class UpdateOutputContractCommandValidatorTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 6, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly _today = new(2026, 12, 6);
    private static readonly Guid _itemId = Guid.NewGuid();

    private static UpdateOutputContractItem Item(Guid? id, DateOnly deadline) =>
        new(id, Guid.NewGuid(), null, Guid.NewGuid(), "Grade A", null, 10m, 1000m, deadline);

    private static UpdateOutputContractCommand Valid() => new()
    {
        Id = Guid.NewGuid(), RowVersion = new byte[8], Reason = "Buyer request", BuyerName = "Buyer",
        SigningDate = _today, ExpiryDate = _today.AddMonths(1), Items = [Item(_itemId, _today.AddDays(5))]
    };

    private static UpdateOutputContractCommandValidator Validator() => new(new FixedTime(_now));

    [Test]
    public void Valid_HasNoErrors_EvenWhenExistingItemKeepsPastDeadline()
    {
        Validator().TestValidate(Valid()).ShouldNotHaveAnyValidationErrors();
        Validator().TestValidate(Valid() with { Items = [Item(_itemId, _today.AddDays(-3))] }).ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void MissingReason_And_NewItemInPast_AreRejected()
    {
        Validator().TestValidate(Valid() with { Reason = " " })
            .ShouldHaveValidationErrorFor(x => x.Reason).WithErrorCode(OutputContractValidationCodes.ReasonRequired);
        Validator().TestValidate(Valid() with { Items = [Item(null, _today.AddDays(-1))] })
            .ShouldHaveAnyValidationError().WithErrorCode(OutputContractValidationCodes.DeliveryDeadlineInPast);
    }

    [Test]
    public void Validate_ItemsWithMultipleInvalidValues_ReturnsIndexedErrorsInRuleOrder()
    {
        var valid = Item(_itemId, _today);
        var invalid = Item(Guid.Empty, _today.AddDays(-1)) with
        {
            FruitTypeId = null,
            VarietyId = Guid.Empty,
            UnitId = Guid.Empty,
            QualityCriteria = " ",
            Grade = new string('X', 101),
            RequiredQuantity = 100_000_000_000_000.0000m,
            AgreedUnitPrice = 1.001m
        };
        var result = Validator().Validate(Valid() with { Items = [valid, invalid, Item(null, _today.AddDays(-1))] });

        Assert.That(result.Errors.Select(error => (error.PropertyName, error.ErrorCode)), Is.EqualTo(new[]
        {
            ("Items[1].Id", OutputContractValidationCodes.ItemsInvalidValue),
            ("Items[1].FruitTypeId", OutputContractValidationCodes.ItemsRequiredField),
            ("Items[1].UnitId", OutputContractValidationCodes.ItemsRequiredField),
            ("Items[1].VarietyId", OutputContractValidationCodes.ItemsInvalidValue),
            ("Items[1].QualityCriteria", OutputContractValidationCodes.ItemsRequiredField),
            ("Items[1].Grade", OutputContractValidationCodes.ItemsInvalidValue),
            ("Items[1].RequiredQuantity", OutputContractValidationCodes.ItemsInvalidValue),
            ("Items[1].AgreedUnitPrice", OutputContractValidationCodes.ItemsInvalidValue),
            ("Items[2].DeliveryDeadline", OutputContractValidationCodes.DeliveryDeadlineInPast)
        }));
    }

    [Test]
    public void DuplicateOrRemovedAndAmendedItem_IsRejected()
    {
        Validator().TestValidate(Valid() with { Items = [Item(_itemId, _today), Item(_itemId, _today)] })
            .ShouldHaveValidationErrorFor(x => x.Items).WithErrorCode(OutputContractValidationCodes.ItemsInvalidValue);
        Validator().TestValidate(Valid() with { RemovedItemIds = [_itemId] })
            .ShouldHaveValidationErrorFor(x => x.RemovedItemIds).WithErrorCode(OutputContractValidationCodes.ItemsInvalidValue);
    }

    [Test]
    public void AppendixVersions_MustMatchTheAppendixUpload()
    {
        var upload = Guid.NewGuid();
        var token = Convert.ToBase64String(new byte[8]);
        Validator().TestValidate(Valid() with { AppendixUploadId = upload, UploadRowVersions = new Dictionary<string, string> { [upload.ToString("D")] = token } })
            .ShouldNotHaveAnyValidationErrors();
        Validator().TestValidate(Valid() with { AppendixUploadId = upload })
            .ShouldHaveValidationErrorFor(x => x.UploadRowVersions).WithErrorCode(OutputContractValidationCodes.UploadRowVersionsInvalidValue);
        Validator().TestValidate(Valid() with { UploadRowVersions = new Dictionary<string, string> { [upload.ToString("D")] = token } })
            .ShouldHaveValidationErrorFor(x => x.UploadRowVersions).WithErrorCode(OutputContractValidationCodes.UploadRowVersionsInvalidValue);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
