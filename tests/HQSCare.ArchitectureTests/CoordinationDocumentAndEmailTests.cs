using HQSCare.Application.Common.Interfaces;
using HQSCare.Infrastructure.Persistence.Repositories;
using HQSCare.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class CoordinationDocumentAndEmailTests
{
    [TestCase("=SUM(A1:A2)")]
    [TestCase(" +1")]
    [TestCase("\ttext")]
    public void Csv_UntrustedFormula_IsQuotedAndNeutralized(string value) =>
        Assert.That(InputCoordinationExportQueries.Escape(value), Does.StartWith("\"'"));

    [Test]
    public void Csv_QuotesAndCommas_AreEscaped() =>
        Assert.That(InputCoordinationExportQueries.Escape("a,\"b\""), Is.EqualTo("\"a,\"\"b\"\"\""));

    [Test]
    public void DocumentSignature_DisguisedExecutable_IsRejected() =>
        Assert.That(CoordinationDocuments.DetectContentType("document.pdf", "MZexecutable"u8.ToArray()), Is.Null);

    [Test]
    public void DocumentSignature_PdfWithMatchingExtension_IsAccepted() =>
        Assert.That(CoordinationDocuments.DetectContentType("document.PDF", "%PDF-1.7"u8.ToArray()), Is.EqualTo("application/pdf"));

    [Test]
    public void EmailQueue_Full_ReturnsFalseWithoutBlocking()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        using var worker = new CampaignPublicationEmailWorker(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<CampaignPublicationEmailWorker>.Instance);
        for (var i = 0; i < 100; i++)
        {
            Assert.That(worker.TryQueue(Guid.NewGuid()), Is.True);
        }
        Assert.That(worker.TryQueue(Guid.NewGuid()), Is.False);
    }

    private sealed class Delivery : ICampaignPublicationEmailDelivery
    {
        public int Attempts { get; private set; }
        public TaskCompletionSource Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task DeliverAsync(Guid campaignId, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Attempts++;
            if (Attempts == 1)
            {
                throw new InvalidOperationException("Simulated delivery failure.");
            }
            Completed.TrySetResult();
            return Task.CompletedTask;
        }
    }

    [Test]
    public async Task EmailQueue_OneDeliveryFails_ContinuesWithNextCampaign()
    {
        var delivery = new Delivery();
        using var services = new ServiceCollection().AddSingleton<ICampaignPublicationEmailDelivery>(delivery).BuildServiceProvider();
        using var worker = new CampaignPublicationEmailWorker(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<CampaignPublicationEmailWorker>.Instance);
        Assert.That(worker.TryQueue(Guid.NewGuid()), Is.True);
        Assert.That(worker.TryQueue(Guid.NewGuid()), Is.True);
        await worker.StartAsync(CancellationToken.None);
        await delivery.Completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await worker.StopAsync(CancellationToken.None);
        Assert.That(delivery.Attempts, Is.EqualTo(2));
    }
}
