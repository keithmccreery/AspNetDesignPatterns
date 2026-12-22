using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

using Asp.Versioning;
using Asp.Versioning.Builder;
using Asp.Versioning.OpenApi;

using DotNetEnv;

using FluentValidation;

using KAM.Common.Authentication;
using KAM.Common.Authorization;
using KAM.Common.Cors;
using KAM.Common.HealthChecks;
using KAM.Common.Logging;
using KAM.Common.OpenApi;
using KAM.Common.RateLimiting;
using KAM.Common.RequestTimeouts;
using KAM.Common.Telemetry;

using Microsoft.Extensions.Options;

using Serilog;

using HttpJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

// Load .env into environment variables before configuration is built, so values like
// Jwt__SigningKey are picked up by the default environment-variables configuration source.
// (No-op when no .env file is found.)
Env.TraversePath().Load();

// ─────────────────────────────  Builder  ─────────────────────────────
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Fail fast on a mis-wired DI graph and on captive-dependency mistakes.
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateOnBuild = true;
    options.ValidateScopes = true;
});

// Bound directly from configuration (not via IOptions<T>) because both the Serilog sink below
// and AddAppTelemetry() need it before the DI container is built. It's also a normal
// SettingsBase<T>, so AddSettings() further down registers IOptions<TelemetrySettings> too —
// this early bind is only for the two call sites that can't wait for that.
TelemetrySettings telemetry = builder.Configuration.GetSection(TelemetrySettings.Section).Get<TelemetrySettings>() ?? new();

// Resolved once, shared by the Serilog sink and AddAppTelemetry() below, so logs and
// traces/metrics can never disagree on which service produced them. Unset in appsettings.json
// on purpose — TelemetryExtensions derives both from this assembly by default; see its remarks.
string telemetryServiceName = TelemetryExtensions.ResolveServiceName(telemetry);
string? telemetryServiceVersion = TelemetryExtensions.ResolveServiceVersion(telemetry);

// Global exception handling → RFC 9457 ProblemDetails (see GlobalExceptionHandler).
builder.Services.AddGlobalExceptionHandler();
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    // RFC 9457: "instance" is a URI reference identifying this occurrence -- the request path
    // (PathBase included, so it's right behind a path-prefixing proxy), not "GET /path".
    context.ProblemDetails.Instance ??=
        $"{context.HttpContext.Request.PathBase}{context.HttpContext.Request.Path}";
    context.ProblemDetails.Extensions["traceId"] =
        System.Diagnostics.Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;
});

// One System.Text.Json configuration: ConfigureJsonSerializer() configures the framework's own
// Minimal API instance, and that *same instance* is what anything injecting
// JsonSerializerOptions (the typed clients) receives, and what KAM.Common's health-check writer
// reads through IOptions<JsonOptions> -- no second copy to
// keep in sync, so a setting added in ConfigureJsonSerializer() can't silently miss one side.
// Need it later in this file? Resolve it: app.Services.GetRequiredService<JsonSerializerOptions>()
// after Build(), or from the IServiceProvider overload of a registration before it. Never `new`
// one here: HttpJsonOptions.SerializerOptions can't be replaced, so a new instance is a copy.
builder.Services.ConfigureHttpJsonOptions(options => ConfigureJsonSerializer(options.SerializerOptions));
builder.Services.AddSingleton(services => services.GetRequiredService<IOptions<HttpJsonOptions>>().Value.SerializerOptions);

// No Kestrel port in code: the platform decides. Locally that's launchSettings.json; the .NET
// container images set ASPNETCORE_HTTP_PORTS=8080; App Service sets its own port variables. A
// hard-coded ListenAnyIP() here would override all of them. Behind a TLS-terminating proxy
// (App Service, a load balancer), set ASPNETCORE_FORWARDEDHEADERS_ENABLED=true in that
// environment so the original scheme and client IP survive the hop -- see README "Deploying".

// Serilog becomes the ILoggerFactory; the rest of the app depends only on ILogger<T>.
// The ControlCharacterSanitizingEnricher strips CR/LF from every event (CWE-117 log injection).
// The OpenTelemetry sink is the one fluent addition to an otherwise declarative
// (appsettings.json) Serilog config — every LogOnFailure(logger) call ships to the same OTLP
// collector as the traces/metrics below, correlated to the active trace automatically.
builder.Services.AddSerilog((services, configuration) =>
{
    configuration
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.With<ControlCharacterSanitizingEnricher>();

    if (telemetry.Enabled)
    {
        configuration.WriteTo.OpenTelemetry(options =>
        {
            // Without this, logs report as "unknown_service:<name>" instead of matching the
            // clean service name ConfigureResource(...) gives the traces/metrics exported by
            // AddAppTelemetry() below — this sink has its own, separate resource.
            options.ResourceAttributes["service.name"] = telemetryServiceName;
            if (telemetryServiceVersion is not null)
            {
                options.ResourceAttributes["service.version"] = telemetryServiceVersion;
            }

            options.ResourceAttributes["host.name"] = TelemetryExtensions.ResolveHostName();

            if (telemetry.OtlpEndpoint is not null)
            {
                options.Endpoint = telemetry.OtlpEndpoint;
            }
        });
    }
});

// Every typed HttpClient gets a User-Agent and the standard Polly resilience pipeline. The
// User-Agent is the same name/version the telemetry reports (Nerdbank.GitVersioning's computed
// version), so an upstream provider's logs and ours name the same build.
ProductInfoHeaderValue userAgent = new(telemetryServiceName, telemetryServiceVersion);
builder.Services.ConfigureHttpClientDefaults(http =>
{
    http.ConfigureHttpClient(client => client.DefaultRequestHeaders.UserAgent.Add(userAgent));
    http.AddStandardResilienceHandler();
});

// URL-segment API versioning: /api/v{version}/... — with one OpenAPI document per version.
// The versioning-aware .AddOpenApi() supersedes a bare services.AddOpenApi() (analyzer AV0029).
builder.Services
    .AddApiVersioning(options =>
    {
        options.DefaultApiVersion = new ApiVersion(1);
        options.AssumeDefaultVersionWhenUnspecified = true;
        options.ReportApiVersions = true;
        options.ApiVersionReader = new UrlSegmentApiVersionReader();
    })
    .AddApiExplorer(options =>
    {
        options.GroupNameFormat = "'v'V";
        options.SubstituteApiVersionInUrl = true;
    })
    .AddOpenApi(options => options.AddBearerSecurityScheme());

// CORS, then authentication ("who is the caller"), then authorization ("what can they do") —
// AddPolicyDrivenAuthorization() builds every named policy (and the fallback) from the
// "Authorization" config section; see its README for why that's separate from AddJwtAuth().
builder.Services.AddCorsPolicy();
builder.Services.AddJwtAuth();
builder.Services.AddPolicyDrivenAuthorization();
builder.Services.AddHttpContextAccessor();

// How long a request may run: a default for every endpoint, plus named policies an endpoint
// opts into with .WithRequestTimeout(...), all from the "RequestTimeouts" config section. A
// timed-out request's CancellationToken is cancelled and the caller gets a 504 ProblemDetails.
builder.Services.AddConfiguredRequestTimeouts();

// How many requests each caller may make: a sliding window per caller (the token's sub, else
// the client IP) for every endpoint, plus named policies an endpoint opts into with
// .RequireRateLimiting(...), all from the "RateLimiting" config section. Over the limit → 429.
builder.Services.AddConfiguredRateLimiting();

// Traces (ASP.NET Core + HttpClient + one span per Pipeline<TContext> step) and metrics
// (+ .NET runtime counters), exported via OTLP alongside the Serilog sink above. Resolves the
// same service name/version as telemetryServiceName/telemetryServiceVersion above internally.
builder.Services.AddAppTelemetry(telemetry);

// Health-check services. Individual checks self-register from the slice that owns them
// (e.g. Features/Weather/WeatherDependencies); the two probes are mapped by MapAppHealthChecks().
// AddMemoryCache() backs the short-lived caching a check may do (e.g. WeatherProviderHealthCheck)
// so the anonymous /health/ready route can't be used to drive unlimited outbound calls.
builder.Services.AddHealthChecks();
builder.Services.AddMemoryCache();

// Both assemblies can define endpoints, settings, dependency modules, handlers, validators,
// and pipeline steps -- Features/ here, and KAM.Common's own JwtOptions + DevTokenEndpoint +
// TokenRequestValidator. Every scan below is given both explicitly; the zero-argument default
// (the calling assembly, i.e. this one) would silently miss KAM.Common's half.
Assembly[] appAssemblies = [typeof(Program).Assembly, typeof(IEndpoint).Assembly];

// FluentValidation validators (request models and settings). Order relative to AddSettings()
// doesn't matter: SettingsBase<T> picks FluentValidation vs DataAnnotations when validation runs.
builder.Services.AddValidatorsFromAssemblies(appAssemblies, includeInternalTypes: true);

// ── Convention-based registration (one assembly scan each) ──
builder.Services.AddSettings(appAssemblies);          // ISettings  → bind + validate settings
builder.Services.AddDependencies(appAssemblies);      // IDependency → feature-owned DI (typed clients, …)
builder.Services.AddEndpoints(appAssemblies);         // IEndpoint   → Minimal API endpoints
builder.Services.AddRequestHandlers(appAssemblies);   // IRequestHandler<,>
builder.Services.AddPipeline();                       // IPipelineFactory
builder.Services.AddPipelineSteps(appAssemblies);     // IPipelineStep<>

// ────────────────────────────────  App  ──────────────────────────────
WebApplication app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSerilogRequestLogging();

app.UseCors(CorsExtensions.PolicyName);
app.UseAuthentication();
app.UseAuthorization();

// After authorization, so the caller is known when their limit is chosen.
app.UseRateLimiter();

// After the rate limiter, so neither an unauthenticated nor a rejected request starts the clock.
app.UseRequestTimeouts();

// OpenAPI document at /openapi/v1.json; Scalar UI at /scalar (Development only). Title/theme
// are this app's own branding, passed in rather than baked into KAM.Common — the library has
// no identity of its own to lend the UI.
app.MapApiReference(title: "AspNetDesignPatterns API", theme: "Mars");

// Liveness + readiness probes at /health/live and /health/ready (root, unversioned, anonymous).
// Check descriptions/exception messages are omitted in Production: the probes are anonymous.
app.MapAppHealthChecks(includeDetails: !app.Environment.IsProduction());

// All feature endpoints live under the versioned group: /api/v1/...
ApiVersionSet apiVersionSet = app
    .NewApiVersionSet()
    .HasApiVersion(new ApiVersion(1))
    .ReportApiVersions()
    .Build();

RouteGroupBuilder versionedApi = app
    .MapGroup("api/v{version:apiVersion}")
    .WithApiVersionSet(apiVersionSet);

app.MapEndpoints(versionedApi);

app.Run();

// ───────────────────────────────  Methods  ───────────────────────────

// The single source of truth for JSON serialization across the app. Applied on top of the
// framework's JsonSerializerDefaults.Web instance (camelCase, case-insensitive reads, numbers
// readable from strings); set here only what differs from or must be pinned beyond that.
static void ConfigureJsonSerializer(JsonSerializerOptions options)
{
    options.PropertyNameCaseInsensitive = true;
    options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    options.WriteIndented = false;
    options.Converters.Add(new JsonStringEnumConverter());
}

/// <summary>Exposed so the test project's <c>WebApplicationFactory&lt;Program&gt;</c> can boot the app.</summary>
public partial class Program;
