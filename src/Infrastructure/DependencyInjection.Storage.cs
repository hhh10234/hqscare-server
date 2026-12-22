using Azure.Identity;
using Azure.ResourceManager;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Findings;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Services;
using HQSCare.Infrastructure.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure;

public static partial class DependencyInjection
{
    private static void AddStagedContractUploads(IServiceCollection services)
    {
        services.AddScoped<IContractUploadClaims, HQSCare.Infrastructure.Storage.ContractUploadClaims>();
        services.AddScoped<IStagedContractUploads, HQSCare.Infrastructure.Storage.StagedContractUploads>();
        services.AddScoped<IStagedContractUploadCleanup, HQSCare.Infrastructure.Storage.StagedContractUploadCleanup>();
        services.AddSingleton<HQSCare.Infrastructure.Storage.StagedUploadMaintenanceCursor>();
        services.AddScoped<IStagedUploadMaintenance, HQSCare.Infrastructure.Storage.StagedUploadMaintenance>();
        services.AddScoped<IStagedContractUploadReconciliation, HQSCare.Infrastructure.Storage.StagedContractUploadReconciliation>();
    }

    private static void AddContractFileStorage(IServiceCollection services)
    {
        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IConfiguration>().GetSection("ContractStorage").Get<HQSCare.Infrastructure.Storage.ContractStorageOptions>()
                ?? throw new InvalidOperationException("ContractStorage configuration is required for real attachment operations.");
            options.Validate();
            Azure.Core.TokenCredential credential = options.CredentialMode switch
            {
                "AzureCli" => new Azure.Identity.AzureCliCredential(),
                "Environment" => new Azure.Identity.EnvironmentCredential(),
                _ => new Azure.Identity.ManagedIdentityCredential(Azure.Identity.ManagedIdentityId.SystemAssigned)
            };
            return new Azure.Storage.Blobs.BlobServiceClient(new Uri(options.ServiceUri), credential);
        });
        services.AddSingleton<IContractFileInventory>(sp => sp.GetRequiredService<HQSCare.Infrastructure.Storage.AzureContractFileStorage>());
        services.AddSingleton<IContractFileMetadataReader>(sp => sp.GetRequiredService<HQSCare.Infrastructure.Storage.AzureContractFileStorage>());
        services.AddSingleton<IContractFileStorage>(sp => sp.GetRequiredService<HQSCare.Infrastructure.Storage.AzureContractFileStorage>());
        services.AddSingleton<HQSCare.Infrastructure.Storage.AzureContractFileStorage>(sp =>
        {
            var options = sp.GetRequiredService<IConfiguration>().GetSection("ContractStorage").Get<HQSCare.Infrastructure.Storage.ContractStorageOptions>()
                ?? throw new InvalidOperationException("ContractStorage configuration is required for real attachment operations.");
            options.Validate();
            return new HQSCare.Infrastructure.Storage.AzureContractFileStorage(
                sp.GetRequiredService<Azure.Storage.Blobs.BlobServiceClient>().GetBlobContainerClient(options.Container), options.OwnedPrefix);
        });
    }

    private static void AddImageDecoder(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DecoderWorkerOptions>()
            .Bind(configuration.GetSection(DecoderWorkerOptions.SectionName))
            .PostConfigure(opt =>
            {
                opt.MaxConcurrentWorkers = Math.Clamp(opt.MaxConcurrentWorkers, 1, 5);
                opt.MaxQueueLength = Math.Clamp(opt.MaxQueueLength, 1, 10);
                if (opt.HardTimeout <= TimeSpan.Zero || opt.HardTimeout > TimeSpan.FromSeconds(2.0))
                {
                    opt.HardTimeout = TimeSpan.FromSeconds(2.0);
                }

                if (opt.ExitReaperTimeout <= TimeSpan.Zero || opt.ExitReaperTimeout > TimeSpan.FromMilliseconds(500))
                {
                    opt.ExitReaperTimeout = TimeSpan.FromMilliseconds(500);
                }

                if (opt.QueueTimeout <= TimeSpan.Zero || opt.QueueTimeout > TimeSpan.FromSeconds(1.0))
                {
                    opt.QueueTimeout = TimeSpan.FromSeconds(1.0);
                }
            });

        services.AddSingleton<IProcessLauncher, DefaultProcessLauncher>();
        if (OperatingSystem.IsWindows())
        {
            services.AddSingleton<IJobObjectService, WindowsJobObjectService>();
        }
        else
        {
            services.AddSingleton<IJobObjectService, PosixProcessContainmentService>();
        }

        services.AddSingleton<IWorkerTransportFactory, DefaultWorkerTransportFactory>();
        services.AddSingleton<DecoderWorkerPool>();
        services.AddSingleton<IImageValidator, OutOfProcessImageValidator>();
        services.AddSingleton<IIngressUploadConcurrencyGate, IngressUploadConcurrencyGate>();
    }

    private static void AddPhotoStorage(IServiceCollection services, IConfiguration configuration, IHostEnvironment? environment)
    {
        services.Configure<PhotoStorageOptions>(configuration.GetSection(PhotoStorageOptions.SectionName));
        services.Configure<AzureBlobStorageOptions>(configuration.GetSection(AzureBlobStorageOptions.SectionName));
        services.Configure<AzureStorageTelemetryOptions>(configuration.GetSection(AzureStorageTelemetryOptions.SectionName));
        services.TryAddSingleton(_ => new ArmClient(CreatePhotoStorageCredential(configuration)));
        services.AddSingleton<AzureStorageTelemetryService>();
        services.AddSingleton<IStorageTelemetrySource>(sp => sp.GetRequiredService<AzureStorageTelemetryService>());
        services.Configure<StorageTelemetryWriterOptions>(configuration.GetSection(StorageTelemetryWriterOptions.SectionName));
        services.AddSingleton(sp => new AzureBlobStorage(
            sp.GetRequiredService<IOptions<AzureBlobStorageOptions>>(),
            CreatePhotoStorageCredential(configuration)));
        services.AddScoped<ITaskPhotoUploadLeaseService, TaskPhotoUploadLeaseService>();
        services.AddScoped<IFindingPhotoUploadLeaseService, FindingPhotoUploadLeaseService>();

        // Environment gate: LocalFileStorage is registered only in Development and Testing environments (ADR-018, SF-04)
        // when Azure Blob Storage URI/container is not explicitly configured.
        // Production fail-closed: In production, no fallback to LocalFileStorage is permitted.
        var azureBlobUri = configuration[$"{AzureBlobStorageOptions.SectionName}:ServiceUri"];
        var azureBlobContainer = configuration[$"{AzureBlobStorageOptions.SectionName}:ContainerName"];
        if (!string.IsNullOrWhiteSpace(azureBlobUri) && !string.IsNullOrWhiteSpace(azureBlobContainer))
        {
            services.AddSingleton<IFileStorage>(sp => sp.GetRequiredService<AzureBlobStorage>());
        }
        else if (environment is not null && (environment.IsDevelopment() || environment.IsEnvironment("Testing")))
        {
            services.Configure<LocalFileStorageOptions>(options =>
            {
                configuration.GetSection(LocalFileStorageOptions.SectionName).Bind(options);

                var webHostEnv = environment as Microsoft.AspNetCore.Hosting.IWebHostEnvironment;
                var hostWebRoot = webHostEnv?.WebRootPath;
                if (string.IsNullOrWhiteSpace(hostWebRoot) && !string.IsNullOrWhiteSpace(environment.ContentRootPath))
                {
                    hostWebRoot = Path.Combine(environment.ContentRootPath, "wwwroot");
                }

                if (!string.IsNullOrWhiteSpace(hostWebRoot))
                {
                    options.WebRootPath = hostWebRoot;
                }
            });
            services.AddSingleton<IFileStorage, LocalFileStorage>();
            if (environment.IsDevelopment())
            {
                services.Replace(ServiceDescriptor.Singleton<IStorageTelemetrySource, LocalStorageTelemetry>());
                var settings = configuration.GetSection(StorageTelemetryWriterOptions.SectionName);
                services.PostConfigure<StorageTelemetryWriterOptions>(writer =>
                {
                    writer.Enabled = settings.GetValue<bool?>(nameof(writer.Enabled)) ?? true;
                    writer.ExclusiveWriterConfirmed = settings.GetValue<bool?>(nameof(writer.ExclusiveWriterConfirmed)) ?? true;
                    writer.InitializeEmptyLedger = settings.GetValue<bool?>(nameof(writer.InitializeEmptyLedger)) ?? true;
                });
            }
        }
    }

    private static DefaultAzureCredential CreatePhotoStorageCredential(IConfiguration configuration)
    {
        var mode = configuration["ContractStorage:CredentialMode"];
        var excludeManagedIdentity = string.Equals(mode, "AzureCli", StringComparison.OrdinalIgnoreCase)
            || string.Equals(mode, "Environment", StringComparison.OrdinalIgnoreCase);

        return new DefaultAzureCredential(new DefaultAzureCredentialOptions
        {
            ExcludeManagedIdentityCredential = excludeManagedIdentity
        });
    }
}
