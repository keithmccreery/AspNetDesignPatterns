using System.Reflection;

using KAM.Common.HealthChecks;

using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace KAM.Common.Telemetry;

/// <summary>
/// Wires ASP.NET Core + <see cref="HttpClient"/> instrumentation and the runtime's metrics to an OTLP exporter,
/// for traces and metrics. Kept separate from logging: Serilog stays the app's
/// <c>ILoggerFactory</c> everywhere else (see <c>CLAUDE.md</c>'s "<c>ILogger&lt;T&gt;</c> only"
/// rule), so the log side is one more <c>WriteTo.OpenTelemetry(...)</c> sink added directly to
/// <c>Program.cs</c>'s existing <c>AddSerilog(...)</c> call, sharing the same
/// <see cref="TelemetrySettings.OtlpEndpoint"/> and calling <see cref="ResolveServiceName"/> /
/// <see cref="ResolveServiceVersion"/> so logs and traces/metrics can never disagree on which
/// service produced them.
/// </summary>
public static class TelemetryExtensions
{
    private const string RUNTIME_METER = "System.Runtime";

    /// <summary>
    /// Registers tracing and metrics, exported via OTLP, when <paramref name="settings"/> says
    /// to. A no-op (returns <paramref name="services"/> unchanged) when
    /// <see cref="TelemetrySettings.Enabled"/> is <see langword="false"/>.
    /// </summary>
    public static IServiceCollection AddAppTelemetry(this IServiceCollection services, TelemetrySettings settings)
    {
        if (!settings.Enabled)
        {
            return services;
        }

        string serviceName = ResolveServiceName(settings);
        string? serviceVersion = ResolveServiceVersion(settings);

        void ConfigureOtlpExporter(OtlpExporterOptions options)
        {
            if (settings.OtlpEndpoint is not null)
            {
                options.Endpoint = new Uri(settings.OtlpEndpoint);
            }
        }

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(serviceName, serviceVersion: serviceVersion)
                .AddAttributes([new KeyValuePair<string, object>("host.name", ResolveHostName())]))
            .WithTracing(tracing => tracing
                .AddSource(ActivitySources.Pipeline.Name)
                .AddAspNetCoreInstrumentation(options => options.Filter = IsTraced)
                .AddHttpClientInstrumentation()
                .AddOtlpExporter(ConfigureOtlpExporter))
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                // GC, JIT, thread pool, exceptions: the runtime's own built-in meter (.NET 9+).
                // OpenTelemetry.Instrumentation.Runtime does only this on .NET 9+, so no package.
                .AddMeter(RUNTIME_METER)
                .AddOtlpExporter(ConfigureOtlpExporter));

        return services;
    }

    /// <summary>
    /// Whether an incoming request gets a trace. Health probes don't: an orchestrator calls them
    /// every few seconds per instance, so their spans would outnumber real requests and pay for
    /// storage while saying nothing a failing probe doesn't already say. They still count in the
    /// request metrics, which is where probe latency belongs.
    /// </summary>
    internal static bool IsTraced(HttpContext context) =>
        !context.Request.Path.StartsWithSegments(HealthCheckExtensions.PathPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// <see cref="TelemetrySettings.ServiceName"/> if set; otherwise the entry assembly's own
    /// name — never a default owned by this library, since <c>KAM.Common</c> has no identity of
    /// its own to report (the same reasoning <c>OpenApiExtensions.MapApiReference</c>'s
    /// <c>title</c> parameter follows, just resolved automatically instead of requiring a
    /// caller-supplied literal, since a sensible default genuinely exists here).
    /// </summary>
    public static string ResolveServiceName(TelemetrySettings settings) =>
        settings.ServiceName
        ?? Assembly.GetEntryAssembly()?.GetName().Name
        ?? "UnknownService";

    /// <summary>
    /// The machine (or container) this instance runs on, reported as the OpenTelemetry
    /// <c>host.name</c> resource attribute so logs, traces and metrics from several instances can
    /// be told apart. A resource attribute rather than a per-event log property: one place,
    /// every signal, no enricher package.
    /// </summary>
    public static string ResolveHostName() => Environment.MachineName;

    /// <summary>
    /// <see cref="TelemetrySettings.ServiceVersion"/> if set; otherwise the entry assembly's
    /// informational version (its <c>&lt;Version&gt;</c>, plus a source-link commit hash on
    /// deterministic builds) — or <see langword="null"/> if neither is available.
    /// </summary>
    public static string? ResolveServiceVersion(TelemetrySettings settings) =>
        settings.ServiceVersion
        ?? Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
}
