using HQSCare.Infrastructure.Services;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Services;

[TestFixture]
public class LocalStorageTelemetryTests
{
    [Test]
    public async Task RealFolder_RefreshesFromDiskAndRejectsUnavailableRoot()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var storage = new LocalFileStorage(Microsoft.Extensions.Options.Options.Create(
                new LocalFileStorageOptions { BasePath = root.FullName }));
            var source = new LocalStorageTelemetry(storage, TimeProvider.System);
            var empty = await source.PollUsedCapacityAsync(CancellationToken.None);
            Assert.That(empty.Value.ObservedBytes, Is.Zero);
            var sub = root.CreateSubdirectory("nested");
            await File.WriteAllBytesAsync(Path.Combine(sub.FullName, "photo.bin"), new byte[157]);
            await File.WriteAllBytesAsync(Path.Combine(root.FullName, "photo.bin"), new byte[31]);
            var current = await source.PollUsedCapacityAsync(CancellationToken.None);
            Assert.That(current.Value.ObservedBytes, Is.EqualTo(188));
            Assert.That(current.Value.ObservedTimestamp, Is.EqualTo(current.Value.PolledAt));
            root.Delete(true);
            var missing = await source.PollUsedCapacityAsync(CancellationToken.None);
            Assert.That(missing.IsFailure, Is.True);
        }
        finally
        {
            if (Directory.Exists(root.FullName))
            {
                root.Delete(true);
            }
        }
    }
}
