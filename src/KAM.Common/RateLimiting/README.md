# RateLimiting

How many requests each caller may make, configured from `appsettings.json`. Built on ASP.NET
Core's own rate limiter (`Microsoft.AspNetCore.RateLimiting`, in the shared framework, so no
package). This folder adds the config binding, the startup validation, how callers are told
apart, and the 429 `ProblemDetails` response.

## Configuration

```json
"RateLimiting": {
  "Default": { "PermitLimit": 100, "Window": "00:01:00", "SegmentsPerWindow": 6 },
  "Policies": {
    "WeatherForecast": { "PermitLimit": 10, "Window": "00:01:00", "SegmentsPerWindow": 6 }
  }
}
```

Every limit is a **sliding window**: at most `PermitLimit` requests in any `Window`. The window
moves forward one segment at a time (here 60s / 6 = 10s), and the requests counted in the
segment that drops off become available again. With one segment it would be a fixed window,
which lets a caller send twice the limit around the moment it resets.

`Default` applies to every endpoint. An endpoint that needs a stricter limit names a policy,
and a request must then pass both:

```csharp
app.MapGet("/weather/forecast", ...)
    .RequireAuthorization(WeatherPolicies.Read)
    .RequireRateLimiting(WeatherRateLimits.WeatherForecast);
```

The policy name is a constant in the slice (`WeatherRateLimits` in the sample app), the same way
authorization and request-timeout policy names are. It can't contain `:` (see
[`Authorization/README.md`](../Authorization/README.md)). `RateLimitingSettingsValidator`
rejects a limit with no permits, no window or no segments at startup. The framework doesn't
check that a named policy exists until the first request to that endpoint, so the sample app's
`EndpointRateLimitingTests` checks every endpoint's policy name against the configuration.

## Who counts as one caller

| The request … | Counts against |
|---|---|
| carries a valid token | its `sub` claim: each user has their own allowance, whatever IP they call from |
| is anonymous (the token endpoint, the OpenAPI document) | the client IP |

`app.UseRateLimiter()` goes after `UseAuthorization()`, so the caller is known when their limit
is chosen. It goes before `UseRequestTimeouts()`, so a rejected request never starts the clock.

**Behind a proxy, set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`.** Otherwise every request
appears to come from the proxy's IP, and all anonymous callers share one allowance. The root
README's *Deploying* notes say the same for logging.

## When a caller is over the limit

The request is rejected at once (nothing is queued: a queued request holds the server while it
waits, and the wait eats into its own request timeout) with **429** and a `ProblemDetails`,
title "Too many requests.", plus the usual `instance` and `traceId`. The framework's default
would be 503, which tells the caller the server is down rather than that they are sending too
much.

The `Retry-After` header gives whole seconds, rounded up. .NET 10's sliding-window limiter
doesn't report when a rejected caller's requests free up (it reports `RetryAfter` from .NET 11),
so until then the header falls back to one segment of the shortest configured window: the
earliest moment any request could be released. A limiter that does report one (fixed window,
token bucket, or the sliding window from .NET 11) has its own time used instead.

**A request a stricter policy rejects costs the default allowance twice.** Measured with
`Default` at 5 and Weather at 2: after two forecasts and a third that Weather rejected, the
caller had one request of the default left, not two. A request the default itself rejects costs
nothing more. This is the framework's middleware, not these settings. It only affects a caller
who keeps sending requests the stricter policy refuses, and they use up the rest of their
allowance faster.

## Never limited: the health probes

`MapAppHealthChecks()` marks `/health/live` and `/health/ready` with `.DisableRateLimiting()`,
which exempts them from the default limit too. An orchestrator whose probes are rejected
restarts healthy instances. `/ready` can't be used to drive outbound calls either: its checks
cache their result.

## What an in-memory limit can't do

- **Limits are per instance.** Each instance counts in its own memory, so with three instances
  a caller can make three times the limit. A limit shared across instances needs a shared
  store (Redis, through a third-party package this repo doesn't take).
- **It's for fair use, not abuse protection.** A flood still reaches the app before it is
  rejected. Stop that at the edge: Azure API Management or Front Door WAF rate-limit rules, AWS
  API Gateway throttling or WAF rate-based rules.
- **Outbound quotas are separate.** These limits count requests *into* the API. The standard
  resilience handler on every typed `HttpClient` has Polly's own rate limiter for calls *out*.
  A stricter inbound limit on an endpoint that spends a provider's quota (Weather's forecast)
  keeps one caller from spending it all.

## Files

| File | Purpose |
|---|---|
| `RateLimitingSettings.cs` | `RateLimitingSettings`, bound from the `RateLimiting` section (`Default` and the named `Policies`), and `SlidingWindowSettings`, one limit. |
| `RateLimitingSettingsValidator.cs` | Every limit needs a `PermitLimit` and `SegmentsPerWindow` of at least 1 and a positive `Window`; a bad named policy is reported by name. |
| `RateLimitingExtensions.cs` | `AddConfiguredRateLimiting()`: builds the framework's `RateLimiterOptions` from the settings (forced at startup by `ValidateOnStart()`), with a per-caller global limiter, one policy per named limit, 429 instead of 503, and the `ProblemDetails` + `Retry-After` response. Pair it with `app.UseRateLimiter()` after `UseAuthorization()`. |
