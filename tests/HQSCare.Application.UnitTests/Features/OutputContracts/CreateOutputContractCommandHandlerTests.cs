using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts.Queries.GetOutputContracts;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Application.Features.OutputContracts.Commands.CreateOutputContract;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Application.Features.OutputContracts.Queries.GetOutputContract;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.OutputContracts;

[TestFixture]
public class CreateOutputContractCommandHandlerTests
{
    private sealed class Repository : IOutputContractRepository
    {
        public List<OutputContract> Added { get; } = [];
        public Task AddAsync(OutputContract contract, CancellationToken ct = default)
        {
            Added.Add(contract);
            return Task.CompletedTask;
        }
        public Task<OutputContract?> GetByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult<OutputContract?>(null);
        public Task<OutputContract?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult<OutputContract?>(null);
    }

    private sealed class Queries : IOutputContractQueries
    {
        public Task<PaginatedList<OutputContractSummaryResponse>> GetPagedAsync(GetOutputContractsQuery query, CancellationToken ct) => throw new NotSupportedException();
        public OutputContractReferences References { get; set; } = new([], [], new Dictionary<Guid, Guid>());
        public OutputContractDetailResponse? Detail { get; set; }
        public int Calls { get; private set; }
        public Task<OutputContractDetailResponse?> GetDetailAsync(Guid id, CancellationToken ct) => Task.FromResult(Detail);
        public Task<OutputContractReferences> GetReferencesAsync(IReadOnlyList<Guid> fruitIds, IReadOnlyList<Guid> unitIds,
            IReadOnlyList<Guid> varietyIds, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(References);
        }
        public Task<OutputContractCompletionState> GetCompletionStateAsync(Guid contractId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<bool> ContractExistsAsync(Guid contractId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PaginatedList<ContractAmendmentResponse>> GetAmendmentsPagedAsync(Guid contractId, int pageNumber, int pageSize, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PaginatedList<AttachmentMetadataResponse>> GetAttachmentsPagedAsync(Guid contractId, int pageNumber, int pageSize, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<ContractAttachmentFile?> FindAttachmentFileAsync(Guid contractId, Guid attachmentId, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private Repository _repository = null!;
    private Queries _queries = null!;
    private FakeChangeHistoryRepository _history = null!;
    private FakeCurrentUser _actor = null!;
    private CreateOutputContractCommand _command = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new Repository();
        _queries = new Queries();
        _history = new FakeChangeHistoryRepository();
        _actor = new FakeCurrentUser(Guid.NewGuid());
        var fruit = Guid.NewGuid();
        var unit = Guid.NewGuid();
        var variety = Guid.NewGuid();
        _queries.References = new OutputContractReferences([fruit], [unit], new Dictionary<Guid, Guid> { [variety] = fruit });
        _command = new CreateOutputContractCommand
        {
            ContractCode = "UC023-UNIT", BuyerName = "Private Buyer", SigningDate = new DateOnly(2026, 11, 16),
            ExpiryDate = new DateOnly(2026, 12, 1),
            Items = [new CreateOutputContractItem(fruit, variety, unit, "Grade A", 100m, 1000m, new DateOnly(2026, 12, 1))]
        };
    }

    private CreateOutputContractCommandHandler Handler() => new(_repository, _queries, _history, _actor,
        new FakeClientIpProvider("198.51.100.42"), TimeProvider.System, new Claims());

    private sealed class Claims : HQSCare.Application.Features.OutputContracts.IContractUploadClaims
    {
        public HQSCare.Application.Features.OutputContracts.ContractDocumentPurpose? LastPurpose { get; private set; }

        public Task<HQSCare.Domain.Common.Result<IReadOnlyList<HQSCare.Application.Features.OutputContracts.ClaimedContractUpload>>> StageClaimsAsync(
            Guid contractId, HQSCare.Application.Features.OutputContracts.ContractDocumentPurpose purpose, IReadOnlyList<Guid> uploadIds,
            IReadOnlyDictionary<string, string> rowVersions, CancellationToken ct,
            HQSCare.Application.Features.OutputContracts.AttachmentOwner? owner = null)
        {
            LastPurpose = purpose;
            return Task.FromResult(uploadIds.Count == 0
                ? HQSCare.Domain.Common.Result.Success<IReadOnlyList<HQSCare.Application.Features.OutputContracts.ClaimedContractUpload>>([])
                : HQSCare.Domain.Common.Result.Failure<IReadOnlyList<HQSCare.Application.Features.OutputContracts.ClaimedContractUpload>>(HQSCare.Domain.Errors.AttachmentErrors.UploadNotFound));
        }
    }

    // GBR-133: a unit that cannot be turned into kilograms could never be delivered; GBR-158: no item is due after the contract expires.
    [TestCase(true, "items[1].unitId", "OutputContract.Items.UnitNotMass")]
    [TestCase(false, "items[1].deliveryDeadline", "OutputContract.DeliveryDeadline.ExceedsExpiry")]
    public async Task Create_ItemThatCannotBeDelivered_IsRefusedWithItsField(bool wrongUnit, string field, string code)
    {
        var box = Guid.NewGuid();
        var references = _queries.References;
        _queries.References = references with { UnitIds = [.. references.UnitIds, box], UnitCodes = new Dictionary<Guid, string> { [box] = "BOX" } };
        var item = _command.Items[0];
        var second = wrongUnit ? item with { UnitId = box } : item with { DeliveryDeadline = _command.ExpiryDate!.Value.AddDays(1) };
        var result = await Handler().Handle(_command with { Items = [item, second] }, CancellationToken.None);
        var failure = ((HQSCare.Application.Common.Validation.ValidationError)result.Error).ValidationErrors.Single();
        Assert.That((failure.Field, failure.Code), Is.EqualTo((field, code)));
        Assert.That(_repository.Added, Is.Empty);
    }

    // GBR-163: kg and quintal take two decimals, a tonne takes three, so every quantity is exact to at least one kilogram.
    [TestCase("KG", false)]
    [TestCase("TA", false)]
    [TestCase("TAN", true)]
    public async Task Create_QuantityWithThreeDecimals_IsAcceptedForTonnesOnly(string unitCode, bool accepted)
    {
        var item = _command.Items[0] with { RequiredQuantity = 1.234m };
        _queries.References = _queries.References with { UnitCodes = new Dictionary<Guid, string> { [item.UnitId!.Value] = unitCode } };
        var result = await Handler().Handle(_command with { Items = [item] }, CancellationToken.None);
        Assert.That(result.IsSuccess, Is.EqualTo(accepted));
        if (!accepted)
        {
            var failure = ((HQSCare.Application.Common.Validation.ValidationError)result.Error).ValidationErrors.Single();
            Assert.That((failure.Field, failure.Code), Is.EqualTo(("items[0].requiredQuantity", "OutputContract.Items.InvalidValue")));
        }
    }

    [Test]
    public async Task Create_ValidDuplicateVarietyItems_StagesAtomicAggregateAndTrustedAudit()
    {
        var result = await Handler().Handle(_command with { Items = [_command.Items[0], _command.Items[0] with { QualityCriteria = "Grade B" }] }, CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_repository.Added, Has.Count.EqualTo(1));
            Assert.That(_repository.Added[0].Status, Is.EqualTo(HQSCare.Domain.Enums.OutputContractStatus.Open));
            Assert.That(_repository.Added[0].ContractItems, Has.Count.EqualTo(2));
            Assert.That(result.Value.Items, Has.Count.EqualTo(2));
            Assert.That(_history.Histories, Has.Count.EqualTo(1));
            Assert.That(_history.Histories[0].ChangedBy, Is.EqualTo(_actor.Id));
            Assert.That(_history.Histories[0].ClientIp, Is.EqualTo("198.51.100.42"));
            Assert.That(_queries.Calls, Is.EqualTo(1));
        });
        var token = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        typeof(OutputContract).GetProperty(nameof(OutputContract.RowVersion))!.SetValue(_repository.Added[0], token);
        Assert.That(result.Value.RowVersion, Is.EqualTo(Convert.ToBase64String(token)));
    }

    [TestCase("fruit", "FruitType.NotFound")]
    [TestCase("unit", "Unit.NotFound")]
    [TestCase("variety", "Variety.NotFound")]
    [TestCase("mismatch", "Variety.NotFound")]
    public async Task Create_InvalidReferences_DoesNotStageAnyWrites(string variant, string code)
    {
        var refs = _queries.References;
        _queries.References = variant switch
        {
            "fruit" => refs with { FruitIds = [] },
            "unit" => refs with { UnitIds = [] },
            "variety" => refs with { VarietyFruitIds = new Dictionary<Guid, Guid>() },
            _ => refs with { VarietyFruitIds = new Dictionary<Guid, Guid> { [_command.Items[0].VarietyId!.Value] = Guid.NewGuid() } }
        };
        var result = await Handler().Handle(_command, CancellationToken.None);
        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(code));
            Assert.That(_repository.Added, Is.Empty);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Create_InvalidCommercialClaim_ReturnsFailureWithoutStagingBusinessWrites()
    {
        var result = await Handler().Handle(_command with { CommercialUploadIds = [Guid.NewGuid()] }, CancellationToken.None);
        Assert.That(result.Error.Code, Is.EqualTo("Attachment.UploadNotFound"));
        Assert.Multiple(() =>
        {
            Assert.That(_queries.Calls, Is.EqualTo(1));
            Assert.That(_repository.Added, Is.Empty);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Detail_MissingAndExisting_ReturnTypedResult()
    {
        var handler = new GetOutputContractQueryHandler(_queries);
        var id = Guid.NewGuid();
        var missing = await handler.Handle(new GetOutputContractQuery(id), CancellationToken.None);
        Assert.That(missing.IsFailure, Is.True);
        Assert.That(missing.Error.Code, Is.EqualTo("OutputContract.NotFound"));
        _queries.Detail = new OutputContractDetailResponse { Id = id, BuyerName = "Private Buyer" };
        var found = await handler.Handle(new GetOutputContractQuery(id), CancellationToken.None);
        Assert.That(found.IsSuccess, Is.True);
        Assert.That(found.Value, Is.SameAs(_queries.Detail));
    }
}
