using System.Reflection;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputCoordination.Commands.SetInputAllocations;
using HQSCare.Application.Features.InputCoordination.Common;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Application.Features.InputCoordination.Validation;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InputCoordination;

[TestFixture]
public class AllocationReasonTests
{
    private sealed class Dependencies(InputCampaign campaign) : IInputCoordinationRepository
    {
        public Task<int> GetAuditRevisionAsync(string entityType, Guid id, CancellationToken ct) => Task.FromResult(0);
        public Task<InputCampaign?> GetCampaignAsync(Guid id, CancellationToken ct) => Task.FromResult<InputCampaign?>(id == campaign.Id ? campaign : null);
        public Task<IReadOnlyList<InputProduct>> GetProductsAsync(IReadOnlyList<Guid> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Unit>> GetUnitsAsync(IReadOnlyList<Guid> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<InventoryItem>> GetInventoryItemsAsync(IReadOnlyList<Guid> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<InputHandover?> GetHandoverAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task AddCampaignAsync(InputCampaign value, CancellationToken ct) => throw new NotSupportedException();
        public Task AddDemandAsync(InputDemand demand, CancellationToken ct) => throw new NotSupportedException();
        public Task AddDeliveryAsync(SupplierDelivery delivery, CancellationToken ct) => throw new NotSupportedException();
        public Task AddHandoverAsync(InputHandover handover, CancellationToken ct) => throw new NotSupportedException();
        public Task AddPublicationNotificationsAsync(InputCampaign value, DateTimeOffset now, CancellationToken ct) => throw new NotSupportedException();
    }

    private static (InputCampaign Campaign, InputDemand[] Demands, SetInputAllocationsCommandHandler Handler) Setup(params int?[] previous)
    {
        var day = new DateOnly(2026, 12, 1);
        var created = InputCampaign.Create("Campaign", InputCampaignMode.DemandCollection, "Supplier", day.AddDays(1));
        Assert.That(created.IsSuccess, Is.True);
        var campaign = created.Value;
        var added = campaign.AddItem(Guid.NewGuid(), Guid.NewGuid(), 1m);
        Assert.That(added.IsSuccess, Is.True);
        var item = added.Value;
        Assert.That(campaign.Publish(day).IsSuccess, Is.True);
        var demands = previous.Select(value =>
        {
            var demand = InputDemand.Create(campaign.Id, item.Id, Guid.NewGuid(), 10m, day, campaign);
            Assert.That(demand.IsSuccess, Is.True);
            return demand.Value;
        }).ToArray();
        // Hydrate the aggregate collection that the persistence repository normally populates.
        var field = typeof(InputCampaign).GetField("_inputDemands", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null);
        var collection = field!.GetValue(campaign) as List<InputDemand>;
        Assert.That(collection, Is.Not.Null);
        collection!.AddRange(demands);
        Assert.That(item.RecordPurchase(1000m, 1m).IsSuccess, Is.True);
        Assert.That(campaign.CloseRegistration(day.AddDays(2)).IsSuccess, Is.True);
        Assert.That(campaign.ConfirmPurchase(demands).IsSuccess, Is.True);
        for (var i = 0; i < previous.Length; i++)
        {
            if (previous[i] is { } quantity)
            {
                Assert.That(demands[i].Allocate(quantity, item, demands).IsSuccess, Is.True);
            }
        }
        var dependencies = new Dependencies(campaign);
        return (campaign, demands, new SetInputAllocationsCommandHandler(dependencies, new InputCoordinationOperationContext()));
    }

    private static SetAllocationsInput Input(InputCampaign campaign, string? reason, params InputDemand[] targets) =>
        new(InputCoordinationVersion.Create(campaign.Id, 0, campaign.CreatedAt, campaign.ModifiedAt), reason,
            targets.Select(x => new AllocationInput(x.Id, 7m)).ToArray());

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task FirstAllocation_BlankReason_Succeeds(string? reason)
    {
        var (campaign, demands, handler) = Setup(null, 5);
        var input = Input(campaign, reason, demands[0]);
        var command = new SetInputAllocationsCommand(campaign.Id, input);
        Assert.That((await new SetInputAllocationsCommandValidator().ValidateAsync(command, CancellationToken.None)).IsValid, Is.True);
        var result = await handler.Handle(command, CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(demands[0].AllocatedQuantity, Is.EqualTo(7m));
            Assert.That(demands[1].AllocatedQuantity, Is.EqualTo(5m), "An omitted allocation must remain untouched.");
        });
    }

    [TestCase(0, null)]
    [TestCase(0, "")]
    [TestCase(0, "   ")]
    [TestCase(5, null)]
    public async Task ExistingAllocation_BlankReason_RejectsEntireMixedPatch(int prior, string? reason)
    {
        var (campaign, demands, handler) = Setup(null, prior);
        var result = await handler.Handle(new SetInputAllocationsCommand(campaign.Id, Input(campaign, reason, demands)), CancellationToken.None);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.TypeOf<ValidationError>());
        var error = (ValidationError)result.Error;
        Assert.Multiple(() =>
        {
            Assert.That(error.ValidationErrors.Single().Field, Is.EqualTo("reason"));
            Assert.That(error.ValidationErrors.Single().Code, Is.EqualTo(InputCoordinationValidationCodes.InputCampaignReasonRequired));
            Assert.That(demands[0].AllocatedQuantity, Is.Null);
            Assert.That(demands[1].AllocatedQuantity, Is.EqualTo((decimal)prior));
        });
    }

    [TestCase(0)]
    [TestCase(5)]
    public async Task ExistingAllocation_WithReason_Succeeds(int prior)
    {
        var (campaign, demands, handler) = Setup(prior);
        var result = await handler.Handle(new SetInputAllocationsCommand(campaign.Id, Input(campaign, "Adjust allocation", demands)), CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(demands[0].AllocatedQuantity, Is.EqualTo(7m));
    }

    [Test]
    public async Task SetAllocations_FullPurchase_ReleasesBeforeApplyingIncrease()
    {
        var (campaign, demands, handler) = Setup(1000, 0);
        var input = new SetAllocationsInput(
            InputCoordinationVersion.Create(campaign.Id, 0, campaign.CreatedAt, campaign.ModifiedAt),
            "Transfer 7 units to the second orchard",
            [new AllocationInput(demands[1].Id, 7m), new AllocationInput(demands[0].Id, 993m)]);

        var result = await handler.Handle(new SetInputAllocationsCommand(campaign.Id, input), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(demands[0].AllocatedQuantity, Is.EqualTo(993m));
            Assert.That(demands[1].AllocatedQuantity, Is.EqualTo(7m));
        });
    }

    [Test]
    public async Task SetAllocations_MissingReason_PrecedesDecimalOverflow()
    {
        var (campaign, demands, handler) = Setup(null, 5);
        var input = OverflowingInput(campaign, demands, reason: null);

        var result = await handler.Handle(new SetInputAllocationsCommand(campaign.Id, input), CancellationToken.None);

        Assert.That(result.Error, Is.TypeOf<ValidationError>());
        var error = (ValidationError)result.Error;
        Assert.Multiple(() =>
        {
            Assert.That(error.ValidationErrors.Single().Code, Is.EqualTo(InputCoordinationValidationCodes.InputCampaignReasonRequired));
            Assert.That(demands[0].AllocatedQuantity, Is.Null);
            Assert.That(demands[1].AllocatedQuantity, Is.EqualTo(5m));
        });
    }

    [Test]
    public void SetAllocations_OverflowingItemTotal_ThrowsBeforeMutatingDemand()
    {
        var (campaign, demands, handler) = Setup(null, 5);
        var input = OverflowingInput(campaign, demands, "Adjust allocation");

        Assert.ThrowsAsync<OverflowException>(async () =>
            await handler.Handle(new SetInputAllocationsCommand(campaign.Id, input), CancellationToken.None));

        Assert.Multiple(() =>
        {
            Assert.That(demands[0].AllocatedQuantity, Is.Null);
            Assert.That(demands[1].AllocatedQuantity, Is.EqualTo(5m));
        });
    }

    private static SetAllocationsInput OverflowingInput(InputCampaign campaign, InputDemand[] demands, string? reason) =>
        new(InputCoordinationVersion.Create(campaign.Id, 0, campaign.CreatedAt, campaign.ModifiedAt), reason,
            [new AllocationInput(demands[0].Id, decimal.MaxValue), new AllocationInput(demands[1].Id, 1m)]);

    [TestCase(500, true)]
    [TestCase(501, false)]
    public void ReasonLength_AppliesToInitialAndExistingAllocationRequests(int length, bool succeeds)
    {
        var input = new SetAllocationsInput(new byte[8], new string('a', length), [new AllocationInput(Guid.NewGuid(), 0m)]);
        var result = new SetInputAllocationsCommandValidator().Validate(new SetInputAllocationsCommand(Guid.NewGuid(), input));
        Assert.That(result.IsValid, Is.EqualTo(succeeds));
        if (!succeeds)
        {
            Assert.That(result.Errors.Single().ErrorCode, Is.EqualTo(InputCoordinationValidationCodes.InputCampaignReasonTooLong));
        }
    }
}
