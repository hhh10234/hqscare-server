using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MemberOrchards;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Application.Features.VarietyLifecycles.Commands.AcknowledgeProtocolAdoption;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.VarietyLifecycles;

[TestFixture]
public sealed class ProtocolAdoptionOrchardSelectionTests
{
    private FakeMemberOrchardRepository _orchards = null!;
    private FakeVarietyLifecycleRepository _lifecycles = null!;
    private FakeProtocolAdoptionRepository _adoptions = null!;
    private FakeChangeHistoryRepository _history = null!;
    private OwnedQueries _queries = null!;
    private Guid _ownerId;
    private Guid _lifecycleId;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _orchards = new FakeMemberOrchardRepository();
        _adoptions = new FakeProtocolAdoptionRepository();
        _lifecycles = new FakeVarietyLifecycleRepository(_adoptions);
        _history = new FakeChangeHistoryRepository();
        _queries = new OwnedQueries(_orchards);
        var lifecycle = VarietyLifecycle.CreatePublished(
            Guid.NewGuid(), "VG-ORCHARD-SELECTION", "Orchard selection protocol",
            new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 2), Guid.NewGuid(),
            "Technical Board", "Agronomy Specialist", "VG-TEST",
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)).Value;
        _lifecycles.Lifecycles.Add(lifecycle);
        _lifecycleId = lifecycle.Id;
    }

    [Test]
    public async Task MissingSelectionWithMultipleOrchards_DoesNotAcknowledgeOrWriteAudit()
    {
        AddOrchard(_ownerId);
        AddOrchard(_ownerId);
        var result = await Handler().Handle(new(_lifecycleId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.SelectionRequired));
            Assert.That(_adoptions.Adoptions.All(a => a.AdoptionStatus == ProtocolAdoptionStatus.PendingAcknowledgment), Is.True);
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_queries.LastOwnerId, Is.EqualTo(_ownerId));
        });
    }

    [Test]
    public async Task MissingSelectionWithKnownFirstBoundary_AcknowledgesThatOrchard()
    {
        AddOrchard(_ownerId);
        var firstBoundary = AddOrchard(_ownerId);
        _orchards.LegacyOwnerOrchardId = firstBoundary.Id;

        var result = await Handler().Handle(new(_lifecycleId), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.MemberOrchardId, Is.EqualTo(firstBoundary.Id));
        Assert.That(_adoptions.Adoptions.Single(a => a.AdoptionStatus == ProtocolAdoptionStatus.Adopted).MemberOrchardId,
            Is.EqualTo(firstBoundary.Id));
        Assert.That(_history.Histories.Single().ChangedBy, Is.EqualTo(_ownerId));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ExplicitSelection_AcknowledgesOnlySelectedOrchardAndUsesJwtActor(bool second)
    {
        var first = AddOrchard(_ownerId);
        var other = AddOrchard(_ownerId);
        var selected = second ? other : first;
        var result = await Handler().Handle(new(_lifecycleId, selected.Id), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.MemberOrchardId, Is.EqualTo(selected.Id));
            Assert.That(_adoptions.Adoptions.Single(a => a.AdoptionStatus == ProtocolAdoptionStatus.Adopted).MemberOrchardId,
                Is.EqualTo(selected.Id));
            Assert.That(_adoptions.Adoptions.Single(a => a.MemberOrchardId != selected.Id).AdoptionStatus,
                Is.EqualTo(ProtocolAdoptionStatus.PendingAcknowledgment));
            Assert.That(_history.Histories.Single().ChangedBy, Is.EqualTo(_ownerId));
            Assert.That(_queries.LastOwnerId, Is.Null, "Explicit selection must not fall back to another orchard.");
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ForeignOrMissingSelection_ReturnsNotFoundWithoutWrites(bool foreign)
    {
        AddOrchard(_ownerId);
        var target = foreign ? AddOrchard(Guid.NewGuid()).Id : Guid.NewGuid();
        var result = await Handler().Handle(new(_lifecycleId, target), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(_adoptions.Adoptions.All(a => a.AdoptionStatus == ProtocolAdoptionStatus.PendingAcknowledgment), Is.True);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task LegacySingleOrchardSelection_RemainsCompatible()
    {
        var orchard = AddOrchard(_ownerId);
        var result = await Handler().Handle(new(_lifecycleId), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.MemberOrchardId, Is.EqualTo(orchard.Id));
    }

    [Test]
    public async Task LegacyNoOrchard_ReturnsNotFound()
    {
        var result = await Handler().Handle(new(_lifecycleId), CancellationToken.None);
        Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
        Assert.That(_history.Histories, Is.Empty);
    }

    [Test]
    public async Task SelectedInactiveOrchard_IsStillRejectedWithoutWrites()
    {
        var orchard = AddOrchard(_ownerId);
        orchard.Deactivate("Not currently producing.");
        var result = await Handler().Handle(new(_lifecycleId, orchard.Id), CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.OrchardInactive));
        Assert.That(_adoptions.Adoptions.All(a => a.AdoptionStatus == ProtocolAdoptionStatus.PendingAcknowledgment), Is.True);
        Assert.That(_history.Histories, Is.Empty);
    }

    private AcknowledgeProtocolAdoptionCommandHandler Handler() => new(
        _lifecycles, _adoptions, _orchards, _queries, _history,
        new FakeCurrentUser(_ownerId), TimeProvider.System, new StubClientIpProvider());

    private MemberOrchard AddOrchard(Guid owner)
    {
        var orchard = MemberOrchard.Create($"Orchard {Guid.NewGuid():N}", "Address", ownerId: owner);
        _orchards.Orchards.Add(orchard);
        var lifecycle = _lifecycles.Lifecycles.Single();
        _adoptions.Adoptions.Add(ProtocolAdoption.Create(lifecycle.Id, orchard.Id, lifecycle.ApprovedAt!.Value));
        return orchard;
    }

    private sealed class StubClientIpProvider : IClientIpProvider
    {
        public string ClientIp => "unknown";
    }

    private sealed class OwnedQueries(FakeMemberOrchardRepository repository) : IMemberOrchardQueries
    {
        public Guid? LastOwnerId { get; private set; }

        public Task<PaginatedList<OwnedOrchardResponse>> GetOwnedPagedAsync(
            Guid ownerId, int pageNumber, int pageSize, string? searchTerm, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            LastOwnerId = ownerId;
            var owned = repository.Orchards.Where(o => o.OwnerId == ownerId).ToArray();
            var items = owned.Take(pageSize).Select(o => new OwnedOrchardResponse(
                o.Id, o.OrchardName, o.Address, o.Status, o.Boundary is not null)).ToArray();
            return Task.FromResult(new PaginatedList<OwnedOrchardResponse>(items, owned.Length, pageNumber, pageSize));
        }

        public Task<PaginatedList<MemberOrchardResponse>> GetAvailableOrchardsPagedAsync(
            int pageNumber, int pageSize, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<MemberOrchardDetailResponse?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<PaginatedList<MemberOrchardDetailResponse>> GetPagedListAsync(
            int pageNumber, int pageSize, string? searchTerm, OrchardStatus? status, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
