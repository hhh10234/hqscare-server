using System.Text.Json;
using Microsoft.Extensions.Configuration;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Diagnostics;

[TestFixture]
public class SerilogConfigurationTests
{
    [Test]
    public void AppSettings_SerilogWriteToSinks_WithOutputTemplate_MustContainTraceId()
    {
        var baseDir = AppContext.BaseDirectory;
        var appsettingsPath = Path.Combine(baseDir, "appsettings.json");
        if (!File.Exists(appsettingsPath))
        {
            appsettingsPath = Path.GetFullPath(Path.Combine(baseDir, "../../../../../src/Api/appsettings.json"));
        }

        Assert.That(File.Exists(appsettingsPath), Is.True, $"appsettings.json not found at {appsettingsPath}");

        var json = File.ReadAllText(appsettingsPath);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.That(root.TryGetProperty("Serilog", out var serilog), Is.True, "Serilog section missing in appsettings.json");
        Assert.That(serilog.TryGetProperty("WriteTo", out var writeTo), Is.True, "Serilog:WriteTo missing in appsettings.json");
        Assert.That(writeTo.ValueKind, Is.EqualTo(JsonValueKind.Array), "Serilog:WriteTo must be an array");

        var sinksWithOutputTemplate = 0;

        foreach (var sink in writeTo.EnumerateArray())
        {
            var sinkName = sink.TryGetProperty("Name", out var nameProp) ? nameProp.GetString() : "Unknown";

            if (sink.TryGetProperty("Args", out var args) &&
                args.TryGetProperty("outputTemplate", out var templateProp))
            {
                var template = templateProp.GetString() ?? string.Empty;
                sinksWithOutputTemplate++;

                Assert.That(template, Does.Contain("{TraceId}"),
                    $"Sink '{sinkName}' outputTemplate must contain '{{TraceId}}' as mandated by .rules/logging.md and ADR-011. Found: {template}");
            }
        }

        Assert.That(sinksWithOutputTemplate, Is.GreaterThanOrEqualTo(1),
            "Anti-vacuous check: at least 1 Serilog sink in appsettings.json must specify Args:outputTemplate.");
    }

    [Test]
    public void ProductionSettings_MergedConfiguration_ContainsBothConsoleAndFileSinks_WithTraceIdAndRollingPolicy()
    {
        var baseDir = AppContext.BaseDirectory;
        var appsettingsPath = Path.Combine(baseDir, "appsettings.json");
        if (!File.Exists(appsettingsPath))
        {
            appsettingsPath = Path.GetFullPath(Path.Combine(baseDir, "../../../../../src/Api/appsettings.json"));
        }

        var appsettingsProdPath = Path.Combine(baseDir, "appsettings.Production.json");
        if (!File.Exists(appsettingsProdPath))
        {
            appsettingsProdPath = Path.GetFullPath(Path.Combine(baseDir, "../../../../../src/Api/appsettings.Production.json"));
        }

        Assert.That(File.Exists(appsettingsProdPath), Is.True, $"appsettings.Production.json not found at {appsettingsProdPath}");

        // Directive 5: appsettings.Production.json only declares File sink at index 1 without re-declaring Console
        var prodJson = File.ReadAllText(appsettingsProdPath);
        using var prodDoc = JsonDocument.Parse(prodJson);
        var prodRoot = prodDoc.RootElement;
        Assert.That(prodRoot.TryGetProperty("Serilog", out var prodSerilog), Is.True, "Serilog section missing in appsettings.Production.json");
        Assert.That(prodSerilog.TryGetProperty("WriteTo", out var prodWriteTo), Is.True, "Serilog:WriteTo missing in appsettings.Production.json");

        // WriteTo in appsettings.Production.json must be an object with numeric index keys (e.g. "1")
        Assert.That(prodWriteTo.ValueKind, Is.EqualTo(JsonValueKind.Object),
            "appsettings.Production.json should define WriteTo as an object with numeric index keys (e.g. \"1\") to add the File sink without clobbering or duplicating index 0.");
        Assert.That(prodWriteTo.TryGetProperty("0", out _), Is.False,
            "appsettings.Production.json must not re-declare index 0 (Console) so Console has a single source of truth.");
        Assert.That(prodWriteTo.TryGetProperty("1", out var fileSinkElement), Is.True,
            "appsettings.Production.json must declare index 1 for the File sink.");

        // Merged configuration test
        var config = new ConfigurationBuilder()
            .AddJsonFile(appsettingsPath, optional: false)
            .AddJsonFile(appsettingsProdPath, optional: false)
            .Build();

        var writeToChildren = config.GetSection("Serilog:WriteTo").GetChildren().ToList();
        Assert.That(writeToChildren, Has.Count.EqualTo(2), "Merged configuration must contain exactly 2 sinks (Console and File).");

        var consoleSink = writeToChildren.FirstOrDefault(c => c["Name"] == "Console");
        Assert.That(consoleSink, Is.Not.Null, "Console sink must exist in merged Production configuration.");
        Assert.That(consoleSink!["Args:outputTemplate"], Does.Contain("{TraceId}"), "Console sink outputTemplate must contain {TraceId}.");

        var fileSink = writeToChildren.FirstOrDefault(c => c["Name"] == "File");
        Assert.That(fileSink, Is.Not.Null, "File sink must exist in merged Production configuration.");

        Assert.Multiple(() =>
        {
            Assert.That(fileSink!["Args:rollingInterval"], Is.EqualTo("Day"), "File sink rollingInterval must be 'Day'.");
            Assert.That(fileSink["Args:retainedFileCountLimit"], Is.EqualTo("30"), "File sink retainedFileCountLimit must be 30.");
            Assert.That(fileSink["Args:outputTemplate"], Does.Contain("{TraceId}"), "File sink outputTemplate must contain {TraceId}.");
            Assert.That(fileSink["Args:path"], Is.Not.Null.And.Not.Empty, "File sink path must be configured.");
        });

        // Ensure every sink with outputTemplate in merged production configuration has {TraceId}
        foreach (var sink in writeToChildren)
        {
            var template = sink["Args:outputTemplate"];
            if (!string.IsNullOrEmpty(template))
            {
                Assert.That(template, Does.Contain("{TraceId}"),
                    $"Sink '{sink["Name"]}' in merged Production configuration must contain {{TraceId}}.");
            }
        }
    }
}
