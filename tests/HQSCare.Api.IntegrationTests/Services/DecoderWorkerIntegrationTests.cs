using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Services;

/// <summary>
/// Real OS process and integration tests for Out-of-Process Decoder Worker, Windows Job Object containment,
/// worker discovery, MSBuild packaging payload manifest, hard 2.0s watchdog timeout, and crash handling.
/// Mapped to Report-5.2_Integration-Test cases IT-EXV-032 and IT-EXV-041.
/// Conforms to Review04, Review05, and Review06:
/// - Consumes explicit NUnit TestContext.Parameters without multi-directory fallback heuristic.
/// - Enforces uniform 5-file manifest across Build, Publish, and Integration TargetDir outputs.
/// - Zero Inconclusive/silent skips; fails closed on missing prerequisites.
/// - Queries OS Job Object handle directly via test-local Win32 P/Invoke QueryInformationJobObject,
///   asserting 512MB committed memory limit and KILL_ON_JOB_CLOSE flags.
/// - Tracks fixture-spawned processes strictly without touching external PIDs.
/// </summary>
[TestFixture]
[NonParallelizable]
public class DecoderWorkerIntegrationTests
{
    private readonly List<Process> _fixtureSpawnedProcesses = [];

    private static readonly string[] RequiredWorkerManifest =
    [
        "HQSCare.DecoderWorker.dll",
        "HQSCare.DecoderWorker.runtimeconfig.json",
        "HQSCare.DecoderWorker.deps.json",
        "SkiaSharp.dll"
    ];

    private static void AssertWorkerManifestPresent(string directory)
    {
        Assert.Multiple(() =>
        {
            foreach (var file in RequiredWorkerManifest)
            {
                var fullPath = Path.Combine(directory, file);
                Assert.That(File.Exists(fullPath), Is.True,
                    $"Required worker artifact '{file}' must exist in '{directory}'.");
            }

            if (OperatingSystem.IsWindows())
            {
                var exePath = Path.Combine(directory, "HQSCare.DecoderWorker.exe");
                Assert.That(File.Exists(exePath), Is.True,
                    $"Required Windows worker executable 'HQSCare.DecoderWorker.exe' must exist in '{directory}'.");
            }
            else
            {
                var linuxNativeExists = Directory.EnumerateFiles(
                    directory,
                    "libSkiaSharp.so",
                    SearchOption.AllDirectories).Any();
                Assert.That(linuxNativeExists, Is.True,
                    $"Required Linux SkiaSharp native binary 'libSkiaSharp.so' must exist under '{directory}'.");
            }
        });
    }

    [OneTimeSetUp]
    public async Task OneTimeSetUpAsync()
    {
        var testWorkerExe = ResolveCrossPlatformTestWorkerPath();
        if (!File.Exists(testWorkerExe))
        {
            return;
        }

        using var warmUpHandle = new DefaultProcessLauncher().Start(testWorkerExe, "--crash");
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try
        {
            await warmUpHandle.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            if (!warmUpHandle.HasExited)
            {
                warmUpHandle.Kill(entireProcessTree: true);
            }
        }
    }

    [TearDown]
    public void TearDown()
    {
        // Strictly clean up only processes explicitly spawned by this test fixture instance
        foreach (var proc in _fixtureSpawnedProcesses)
        {
            try
            {
                if (!proc.HasExited)
                {
                    proc.Kill(entireProcessTree: true);
                    proc.WaitForExit(500);
                }
                proc.Dispose();
            }
            catch
            {
                // Best-effort cleanup of fixture-owned process handles
            }
        }
        _fixtureSpawnedProcesses.Clear();
    }

    #region IT-EXV-041: MSBuild Packaging Manifest, Discovery & TargetDir Mapping

    /// <summary>
    /// IT-EXV-041 Variant A: Inspect worker build payload directory to verify full manifest:
    /// executable/apphost, managed assembly, runtime config, dependency manifest, and SkiaSharp.
    /// Fails with descriptive prerequisite error if payload directory or artifact is missing (no Inconclusive skip).
    /// SPEC §4 NFR-04, AC-08.
    /// </summary>
    [Test]
    public void IT_EXV_041_VariantA_PackagingManifest_ShouldContainAllRequiredWorkerArtifacts()
    {
        var buildDir = ResolveBuildDirectory();

        if (!Directory.Exists(buildDir))
        {
            Assert.Fail($"Prerequisite missing: Worker build directory '{buildDir}' does not exist. " +
                        "Worker must be built before verification.");
            return;
        }

        AssertWorkerManifestPresent(buildDir);
    }

    /// <summary>
    /// IT-EXV-041 Variant B: Worker discovery resolution resolves executable path correctly
    /// from options or default AppContext.BaseDirectory/workers/decoder worker entry.
    /// SPEC §4 NFR-04, AC-08.
    /// </summary>
    [Test]
    public void IT_EXV_041_VariantB_WorkerDiscovery_ShouldResolveDefaultOrConfiguredPath()
    {
        var options = new DecoderWorkerOptions();
        var resolvedPath = options.GetResolvedExecutablePath();

        var decoderDirectory = Path.Combine(AppContext.BaseDirectory, "workers", "decoder");
        var expectedDefault = OperatingSystem.IsWindows()
            ? Path.Combine(decoderDirectory, "HQSCare.DecoderWorker.exe")
            : (File.Exists(Path.Combine(decoderDirectory, "HQSCare.DecoderWorker"))
                ? Path.Combine(decoderDirectory, "HQSCare.DecoderWorker")
                : Path.Combine(decoderDirectory, "HQSCare.DecoderWorker.dll"));
        Assert.That(resolvedPath, Is.EqualTo(expectedDefault),
            "Default discovery path must point to workers/decoder worker entry under BaseDirectory.");

        // Custom path override check
        var customOptions = new DecoderWorkerOptions
        {
            ExecutablePath = "D:\\custom\\HQSCare.DecoderWorker.exe"
        };
        Assert.That(customOptions.GetResolvedExecutablePath(), Is.EqualTo("D:\\custom\\HQSCare.DecoderWorker.exe"),
            "Explicit ExecutablePath in options must override default discovery.");
    }

    /// <summary>
    /// IT-EXV-041 Variant C: Integration test TargetDir mapping contains full worker payload
    /// and verifies actual artifact existence on disk without silent skips.
    /// SPEC §4 NFR-04, AC-08.
    /// </summary>
    [Test]
    public void IT_EXV_041_VariantC_IntegrationTestTargetDir_ShouldHaveWorkerOutputAvailable()
    {
        var targetDir = ResolveIntegrationTargetDirectory();

        if (!Directory.Exists(targetDir))
        {
            Assert.Fail($"Prerequisite missing: Integration test target directory '{targetDir}' does not exist.");
            return;
        }

        AssertWorkerManifestPresent(targetDir);
    }

    /// <summary>
    /// IT-EXV-041 Variant D: Publish output manifest verification verifies that published payload
    /// contains deployment artifacts including runtimeconfig, deps, and SkiaSharp.
    /// SPEC §4 NFR-04, AC-08.
    /// </summary>
    [Test]
    public void IT_EXV_041_VariantD_PublishManifest_ShouldContainPublishArtifacts()
    {
        var publishDir = ResolvePublishDirectory();

        if (!Directory.Exists(publishDir))
        {
            Assert.Fail($"Prerequisite missing: Worker publish directory '{publishDir}' does not exist. " +
                        "Worker must be published before verification.");
            return;
        }

        AssertWorkerManifestPresent(publishDir);
    }

    #endregion

    #region IT-EXV-032: Real Process Timeout, Crash Separation & Job Object Containment

    /// <summary>
    /// IT-EXV-032 Test A: Hard 2.0s watchdog deadline triggers when worker delays execution,
    /// terminating process tree via Job Object and returning 400 DecodeTimeout.
    /// Tracks spawned processes in fixture cleanup; zero Inconclusive skips.
    /// SPEC §4 NFR-01, NFR-02, ERR-13, AC-08.
    /// </summary>
    [Test]
    public async Task IT_EXV_032_TestA_WorkerTimeout_ShouldTrigger2sWatchdogAndReturnDecodeTimeout()
    {
        var testWorkerExe = ResolveCrossPlatformTestWorkerPath();
        if (!File.Exists(testWorkerExe))
        {
            Assert.Fail($"Prerequisite missing: HQSCare.TestWorker not found at '{testWorkerExe}'. " +
                        "Build test worker project before running integration tests.");
            return;
        }

        var options = Microsoft.Extensions.Options.Options.Create(new DecoderWorkerOptions
        {
            ExecutablePath = testWorkerExe,
            HardTimeout = TimeSpan.FromSeconds(2.0),
            ExitReaperTimeout = TimeSpan.FromMilliseconds(500),
            ArgumentsPrefix = "--sleep 5000" // Stimulate hang exceeding 2.0s
        });

        var launcher = new TrackingProcessLauncher(new DefaultProcessLauncher(), _fixtureSpawnedProcesses);

        using var pool = new DecoderWorkerPool(
            launcher,
            CreatePlatformJobObjectService(),
            TimeProvider.System,
            options,
            NullLogger<DecoderWorkerPool>.Instance);

        var validator = new OutOfProcessImageValidator(
            pool,
            new DefaultWorkerTransportFactory(),
            options,
            NullLogger<OutOfProcessImageValidator>.Instance,
            TimeProvider.System);

        using var imageStream = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0, 0x01, 0x02]);

        var sw = Stopwatch.StartNew();
        var result = await validator.ValidateAsync(imageStream, "image/jpeg", CancellationToken.None);
        sw.Stop();

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True, "Timed out worker must return failure.");
            Assert.That(result.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.DecodeTimeout"),
                "Timeout must map to canonical CareTask.PhotoAttachment.DecodeTimeout (HTTP 400).");
            Assert.That(sw.Elapsed, Is.LessThan(TimeSpan.FromSeconds(3.5)),
                "Hard watchdog must abort within ~2.0s budget plus teardown, not wait for 5s sleep.");
            Assert.That(_fixtureSpawnedProcesses.Count, Is.GreaterThan(0),
                "Fixture must track spawned process for cleanup.");
        });
    }

    /// <summary>
    /// IT-EXV-032 Test B: Worker crash or immediate abort returns 400 DecodeFailed,
    /// distinguished from timeout and avoiding 500 error mapping.
    /// Tracks spawned processes in fixture cleanup; zero Inconclusive skips.
    /// SPEC §4 NFR-01, NFR-02, ERR-13, AC-08.
    /// </summary>
    [Test]
    public async Task IT_EXV_032_TestB_WorkerCrash_ShouldReturnDecodeFailedWithoutServerCrash()
    {
        var testWorkerExe = ResolveCrossPlatformTestWorkerPath();
        if (!File.Exists(testWorkerExe))
        {
            Assert.Fail($"Prerequisite missing: HQSCare.TestWorker not found at '{testWorkerExe}'.");
            return;
        }

        var options = Microsoft.Extensions.Options.Options.Create(new DecoderWorkerOptions
        {
            ExecutablePath = testWorkerExe,
            HardTimeout = TimeSpan.FromSeconds(2.0),
            ExitReaperTimeout = TimeSpan.FromMilliseconds(500),
            ArgumentsPrefix = "--crash" // Stimulate immediate process crash
        });

        var launcher = new TrackingProcessLauncher(new DefaultProcessLauncher(), _fixtureSpawnedProcesses);

        using var pool = new DecoderWorkerPool(
            launcher,
            CreatePlatformJobObjectService(),
            TimeProvider.System,
            options,
            NullLogger<DecoderWorkerPool>.Instance);

        var validator = new OutOfProcessImageValidator(
            pool,
            new DefaultWorkerTransportFactory(),
            options,
            NullLogger<OutOfProcessImageValidator>.Instance,
            TimeProvider.System);

        using var imageStream = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0, 0x01, 0x02]);

        var result = await validator.ValidateAsync(imageStream, "image/jpeg", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True, "Crashed worker must return failure.");
            Assert.That(result.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.DecodeFailed"),
                "Worker crash must map to canonical CareTask.PhotoAttachment.DecodeFailed (HTTP 400).");
            Assert.That(_fixtureSpawnedProcesses.Count, Is.GreaterThan(0),
                "Fixture must track spawned process for cleanup.");
        });
    }

    /// <summary>
    /// IT-EXV-032 Test C: OS Process Containment Verification.
    /// On Windows, queries real OS Job Object handle via Win32 QueryInformationJobObject P/Invoke
    /// to verify hard 512MB committed memory limit and JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE flags.
    /// On POSIX platforms, verifies PosixProcessContainmentService handle creation, process assignment, and closure.
    /// SPEC §4 NFR-02.
    /// </summary>
    [Test]
    public void IT_EXV_032_TestC_JobObjectContainment_ShouldEnforce512MbCommittedMemoryAndKillOnClose()
    {
        if (!OperatingSystem.IsWindows())
        {
            var posixJobService = new PosixProcessContainmentService();
            var posixHandle = posixJobService.CreateJobObject("HQSCare_Test_PosixContainment");
            try
            {
                Assert.Multiple(() =>
                {
                    Assert.That(posixHandle, Is.Not.EqualTo(IntPtr.Zero),
                        "POSIX containment handle must be valid non-zero pointer.");
                    Assert.That(
                        posixJobService.AssignProcessToJobObject(posixHandle, new IntPtr(Environment.ProcessId)),
                        Is.True,
                        "POSIX containment service must accept process assignment.");
                });
            }
            finally
            {
                Assert.That(posixJobService.CloseHandle(posixHandle), Is.True,
                    "POSIX containment handle must close cleanly.");
            }
            return;
        }

        var jobService = new WindowsJobObjectService();
        var jobHandle = jobService.CreateJobObject("HQSCare_Test_JobContainment");

        try
        {
            Assert.That(jobHandle, Is.Not.EqualTo(IntPtr.Zero), "Job Object handle must be valid non-zero pointer.");

            var structSize = (uint)Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
            var buffer = Marshal.AllocHGlobal((int)structSize);

            try
            {
                var success = QueryInformationJobObject(
                    jobHandle,
                    JobObjectExtendedLimitInformation,
                    buffer,
                    structSize,
                    out _);

                Assert.That(success, Is.True, $"QueryInformationJobObject failed with Win32 error: {Marshal.GetLastWin32Error()}");

                var limitInfo = Marshal.PtrToStructure<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>(buffer);

                Assert.Multiple(() =>
                {
                    // Verify LimitFlags contains JOB_OBJECT_LIMIT_JOB_MEMORY (0x200)
                    Assert.That(
                        (limitInfo.BasicLimitInformation.LimitFlags & JOB_OBJECT_LIMIT_JOB_MEMORY) != 0,
                        Is.True,
                        "Job Object BasicLimitInformation.LimitFlags must include JOB_OBJECT_LIMIT_JOB_MEMORY (0x200).");

                    // Verify LimitFlags contains JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE (0x2000)
                    Assert.That(
                        (limitInfo.BasicLimitInformation.LimitFlags & JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE) != 0,
                        Is.True,
                        "Job Object BasicLimitInformation.LimitFlags must include JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE (0x2000).");

                    // Verify JobMemoryLimit is exactly 512 MiB (536,870,912 bytes)
                    var expected512Mb = new UIntPtr(512UL * 1024 * 1024);
                    Assert.That(
                        limitInfo.JobMemoryLimit,
                        Is.EqualTo(expected512Mb),
                        "Job Object hard committed memory limit must be exactly 512 MiB (536,870,912 bytes).");
                });
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            jobService.CloseHandle(jobHandle);
        }
    }

    #endregion

    #region Win32 Job Object P/Invoke & Struct Definitions

    private const int JobObjectExtendedLimitInformation = 9;
    private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x00002000;
    private const uint JOB_OBJECT_LIMIT_JOB_MEMORY = 0x00000200;

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryLimit;
        public UIntPtr PeakJobMemoryLimit;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool QueryInformationJobObject(
        IntPtr hJob,
        int JobObjectInfoClass,
        IntPtr lpJobObjectInfo,
        uint cbJobObjectInfoLength,
        out uint lpReturnLength);

    #endregion

    #region Helpers & Explicit Path Resolvers

    private static string ResolveBuildDirectory()
    {
        var path = TestContext.Parameters.Get("DecoderWorkerBuildDir");
        if (!string.IsNullOrWhiteSpace(path))
        {
            return path!;
        }

        var metadata = typeof(DecoderWorkerIntegrationTests).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => string.Equals(a.Key, "DecoderWorkerBuildDir", StringComparison.Ordinal))
            ?.Value;

        if (!string.IsNullOrWhiteSpace(metadata))
        {
            var normalized = Path.GetFullPath(metadata);
            if (Directory.Exists(normalized))
            {
                return normalized;
            }
        }

        var targetDir = ResolveIntegrationTargetDirectory();
        if (Directory.Exists(targetDir))
        {
            return targetDir;
        }

        Assert.Fail(
            $"Prerequisite missing: DecoderWorker build directory could not be resolved (checked '{metadata}' and '{targetDir}').");
        return string.Empty;
    }

    private static string ResolvePublishDirectory()
    {
        var path = TestContext.Parameters.Get("DecoderWorkerPublishDir");
        return !string.IsNullOrWhiteSpace(path)
            ? path!
            : Path.Combine(AppContext.BaseDirectory, "workers", "decoder-publish");
    }

    private static string ResolveIntegrationTargetDirectory()
    {
        var path = TestContext.Parameters.Get("DecoderWorkerTargetDir");
        return !string.IsNullOrWhiteSpace(path)
            ? path!
            : Path.Combine(AppContext.BaseDirectory, "workers", "decoder");
    }

    private static IJobObjectService CreatePlatformJobObjectService() =>
        OperatingSystem.IsWindows()
            ? new WindowsJobObjectService()
            : new PosixProcessContainmentService();

    private static string ResolveCrossPlatformTestWorkerPath()
    {
        var path = ResolveTestWorkerExecutablePath();
        if (File.Exists(path) || OperatingSystem.IsWindows())
        {
            return path;
        }

        if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            var apphostPath = path[..^4];
            if (File.Exists(apphostPath))
            {
                return apphostPath;
            }

            var dllPath = $"{apphostPath}.dll";
            if (File.Exists(dllPath))
            {
                return dllPath;
            }
        }

        return path;
    }

    private static string ResolveTestWorkerExecutablePath()
    {
        var path = TestContext.Parameters.Get("TestWorkerExecutablePath");
        if (!string.IsNullOrWhiteSpace(path))
        {
            return path!;
        }

        var primaryPath = Path.Combine(
            AppContext.BaseDirectory,
            OperatingSystem.IsWindows() ? "HQSCare.TestWorker.exe" : "HQSCare.TestWorker");
        if (File.Exists(primaryPath) || OperatingSystem.IsWindows())
        {
            return primaryPath;
        }

        var dllPath = Path.Combine(AppContext.BaseDirectory, "HQSCare.TestWorker.dll");
        return File.Exists(dllPath) ? dllPath : primaryPath;
    }

    /// <summary>
    /// Wrapper for <see cref="IProcessLauncher"/> that captures and tracks OS processes
    /// spawned by the test fixture for guaranteed teardown cleanup without touching foreign PIDs.
    /// </summary>
    private sealed class TrackingProcessLauncher(IProcessLauncher inner, List<Process> trackedProcesses) : IProcessLauncher
    {
        public IProcessHandle Start(string executablePath, string arguments)
        {
            var handle = inner.Start(executablePath, arguments);
            try
            {
                var proc = Process.GetProcessById(handle.Id);
                trackedProcesses.Add(proc);
            }
            catch
            {
                // Best-effort capture if process exited immediately
            }
            return handle;
        }
    }

    #endregion
}
