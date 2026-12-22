using KAM.Common.Telemetry;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using OpenTelemetry;
using OpenTelemetry.Instrumentation.AspNetCore;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace KAM.Common.Tests.Telemetry;

[TestFixture]
public class TelemetryExtensionsTests
{
    [Test]
    public void AddAppTelemetry_registers_a_TracerProvider_and_MeterProvider_when_enabled()
    {
        // Arrange
        ServiceCollection services = new();

        // Act
        services.AddAppTelemetry(new TelemetrySettings { Enabled = true });
        using ServiceProvider provider = services.BuildServiceProvider();

        // Assert
        using (new AssertionScope())
        {
            provider.GetService<TracerProvider>().Should().NotBeNull();
            provider.GetService<MeterProvider>().Should().NotBeNull();
        }
    }

    [Test]
    public void AddAppTelemetry_tags_the_resource_with_the_host_name()
    {
        // Arrange
        ServiceCollection services = new();
        services.AddAppTelemetry(new TelemetrySettings { Enabled = true, ServiceName = "test-service" });
        using ServiceProvider provider = services.BuildServiceProvider();

        // Act
        Dictionary<string, object> attributes = provider.GetRequiredService<TracerProvider>()
            .GetResource().Attributes.ToDictionary(attribute => attribute.Key, attribute => attribute.Value, StringComparer.Ordinal);

        // Assert — one host.name per instance, so several instances' signals can be told apart.
        using (new AssertionScope())
        {
            attributes.Should().Contain("host.name", Environment.MachineName);
            attributes.Should().Contain("service.name", "test-service");
        }
    }

    [TestCase("/health/live", false)]
    [TestCase("/health/ready", false)]
    [TestCase("/HEALTH/live", false)]
    [TestCase("/api/v1/weather/forecast", true)]
    [TestCase("/healthy-recipes", true)]
    public void AddAppTelemetry_traces_every_request_except_the_health_probes(string path, bool expected)
    {
        // Arrange
        ServiceCollection services = new();
        services.AddAppTelemetry(new TelemetrySettings { Enabled = true });
        using ServiceProvider provider = services.BuildServiceProvider();
        Func<HttpContext, bool> filter = provider.GetRequiredService<IOptionsMonitor<AspNetCoreTraceInstrumentationOptions>>()
            .Get(Options.DefaultName).Filter!;
        DefaultHttpContext context = new();
        context.Request.Path = path;

        // Act & Assert
        filter(context).Should().Be(expected);
    }

    [Test]
    public void AddAppTelemetry_collects_the_runtimes_built_in_metrics()
    {
        // Arrange — an extra reader alongside the OTLP one, to see what the provider collects
        CollectingExporter exporter = new();
        ServiceCollection services = new();
        services.AddAppTelemetry(new TelemetrySettings { Enabled = true });
        services.ConfigureOpenTelemetryMeterProvider(metrics => metrics.AddReader(new BaseExportingMetricReader(exporter)));
        using ServiceProvider provider = services.BuildServiceProvider();
        GC.Collect();

        // Act
        provider.GetRequiredService<MeterProvider>().ForceFlush();

        // Assert — names from the System.Runtime meter, e.g. dotnet.gc.collections
        exporter.Names.Should().Contain(name => name.StartsWith("dotnet.gc.", StringComparison.Ordinal));
    }

    [Test]
    public void AddAppTelemetry_registers_nothing_when_disabled()
    {
        // Arrange — the no-collector-running case still has to boot cleanly; this proves the
        // "off" switch skips OpenTelemetry registration entirely rather than registering an
        // exporter that will just fail quietly.
        ServiceCollection services = new();

        // Act
        services.AddAppTelemetry(new TelemetrySettings { Enabled = false });
        using ServiceProvider provider = services.BuildServiceProvider();

        // Assert
        using (new AssertionScope())
        {
            provider.GetService<TracerProvider>().Should().BeNull();
            provider.GetService<MeterProvider>().Should().BeNull();
        }
    }

    [Test]
    public void ResolveServiceName_prefers_the_configured_value_over_the_entry_assembly()
    {
        // Arrange & Act & Assert
        TelemetryExtensions.ResolveServiceName(new TelemetrySettings { ServiceName = "custom-service" })
            .Should().Be("custom-service");
    }

    [Test]
    public void ResolveServiceName_falls_back_to_the_entry_assembly_when_unconfigured()
    {
        // Arrange & Act
        string resolved = TelemetryExtensions.ResolveServiceName(new TelemetrySettings());

        // Assert — under the test runner, the entry assembly is the test host, not KAM.Common;
        // the point is that *some* non-empty name is derived, not a specific one.
        resolved.Should().NotBeNullOrEmpty();
    }

    [Test]
    public void ResolveServiceVersion_prefers_the_configured_value_over_the_entry_assembly()
    {
        // Arrange & Act & Assert
        TelemetryExtensions.ResolveServiceVersion(new TelemetrySettings { ServiceVersion = "9.9.9" })
            .Should().Be("9.9.9");
    }
}

/// <summary>Records the name of every metric it's handed.</summary>
internal sealed class CollectingExporter : BaseExporter<Metric>
{
    public List<string> Names { get; } = [];

    public override ExportResult Export(in Batch<Metric> batch)
    {
        foreach (Metric metric in batch)
        {
            Names.Add(metric.Name);
        }

        return ExportResult.Success;
    }
}
