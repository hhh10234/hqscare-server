using HQSCare.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public sealed class HostedWorkerRegistrationTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void AddInfrastructure_RegistersWorkersOnlyForApiRuntime(bool isDocumentGenerationRun)
    {
        var services = new ServiceCollection();
        services.AddInfrastructure(new ConfigurationBuilder().Build(), isDocumentGenerationRun: isDocumentGenerationRun);

        // Framework services are not application workers. Do not construct or start either here.
        var hostedServices = services
            .Where(service => service.ServiceType == typeof(IHostedService)
                && service.ImplementationType?.Assembly == typeof(HQSCare.Infrastructure.AssemblyMarker).Assembly)
            .ToArray();
        if (isDocumentGenerationRun)
        {
            Assert.That(hostedServices, Is.Empty);
            return;
        }

        string[] expectedWorkers =
        [
            "StagedUploadMaintenanceWorker",
            "Fe02NotificationWorker",
            "SecurityOperationReconciliationWorker",
            "AuditIpRetentionWorker",
            "WorkerPiiRetentionWorker",
            "PasswordResetDeliveryWorker",
            "InputCampaignClosureWorker",
            "SeasonalCarePlanEffectiveAdjustmentProcessor",
            "CareDueReminderJob",
            "StageReviewReminderJob",
            "SupplyDeadlineReminderJob",
            "MonitorMandatoryProtocolDeadlinesJob",
            "StorageTelemetryWriter"
        ];
        Assert.That(hostedServices.Select(service => service.ImplementationType?.Name), Is.EqualTo(expectedWorkers));
    }
}
