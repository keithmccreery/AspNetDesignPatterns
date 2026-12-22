using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AspNetDesignPatterns.Api.Features.Weather.Services.OpenMeteo;

/// <summary>
/// Readiness check for the open-meteo dependency. Reports <see cref="HealthStatus.Degraded"/>
/// (not <see cref="HealthStatus.Unhealthy"/>) when the provider is down: the forecast endpoint
/// degrades gracefully to a 502 <c>ProblemDetails</c> and the rest of the API keeps working,
/// so the instance is still "ready" — the check just surfaces the problem in the report.
/// </summary>
/// <remarks>
/// Uses its own <see cref="HttpClient"/> (registered in <see cref="OpenMeteoDependencies"/> with
/// the resilience handler removed and a short timeout) so a probe is one fast request, not a
/// retrying Polly pipeline. The result is cached for <see cref="CacheDuration"/>: <c>/health/ready</c>
/// is anonymous, so without a cache every unauthenticated request drives one outbound call to
/// open-meteo — a cost/traffic-amplification vector, and unnecessary besides (readiness does
/// not need fresher-than-a-few-seconds data).
/// </remarks>
internal sealed class WeatherProviderHealthCheck : IHealthCheck
{
    // A minimal but valid forecast request: null island, one day. We only inspect the status.
    private const string PROBE_PATH = "/v1/forecast?latitude=0&longitude=0&forecast_days=1&timezone=UTC";
    private const string CACHE_KEY = "AspNetDesignPatterns.HealthChecks.WeatherProvider";

    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(15);

    private readonly HttpClient _httpClient;
    private readonly IMemoryCache _cache;

    public WeatherProviderHealthCheck(HttpClient httpClient, IMemoryCache cache)
    {
        _httpClient = httpClient;
        _cache = cache;
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        // The cache holds the in-flight probe *Task*, not its result, and the probe runs on no
        // caller's token (its HttpClient's own 5s timeout bounds it). Two consequences:
        //  - A caller that disconnects mid-probe only stops *waiting* (WaitAsync); the shared
        //    probe completes and caches the real answer, rather than a "Degraded" caused by
        //    one client hanging up.
        //  - Callers arriving while a probe is in flight await the same Task instead of
        //    starting their own. IMemoryCache takes no lock, so two callers missing in the
        //    instant before the entry is set can still each start one -- a narrow race, not a
        //    stampede. (HybridCache is the framework type that closes it entirely.)
        Task<HealthCheckResult> probe = _cache.GetOrCreate(CACHE_KEY, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheDuration;
            return ProbeAsync();
        })!;

        return probe.WaitAsync(cancellationToken);
    }

    private async Task<HealthCheckResult> ProbeAsync()
    {
        try
        {
            using HttpResponseMessage response = await _httpClient.GetAsync(PROBE_PATH, CancellationToken.None);

            return response.IsSuccessStatusCode
                ? HealthCheckResult.Healthy($"open-meteo responded {response.StatusCode}.")
                : HealthCheckResult.Degraded($"open-meteo responded {response.StatusCode}.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            // With no caller token, a TaskCanceledException here can only be the client's own
            // timeout -- the provider genuinely didn't answer in time.
            return HealthCheckResult.Degraded("open-meteo is unreachable.", ex);
        }
    }
}
