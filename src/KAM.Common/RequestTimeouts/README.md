# RequestTimeouts

How long a request may run before the server stops working on it, configured from
`appsettings.json`. Built on ASP.NET Core's own request-timeout middleware
(`Microsoft.AspNetCore.Http.Timeouts`, in the shared framework, so no package). This folder
adds the config binding, the startup validation and the `ProblemDetails` response.

## Configuration

```json
"RequestTimeouts": {
  "Default": "00:00:10",
  "Policies": {
    "WeatherForecast": "00:00:20"
  }
}
```

`Default` applies to every endpoint. An endpoint that needs a different limit names a policy:

```csharp
app.MapGet("/weather/forecast", ...)
    .RequireAuthorization(WeatherPolicies.Read)
    .ProducesProblem(StatusCodes.Status504GatewayTimeout)
    .WithRequestTimeout(WeatherTimeouts.WeatherForecast); // last: it returns IEndpointConventionBuilder
```

The policy name is a constant in the slice (`WeatherTimeouts` in the sample app), the same way
authorization policy names are: this library holds the mechanism, the app owns its policies.
The name can't contain `:` (see [`Authorization/README.md`](../Authorization/README.md) for
why). `RequestTimeoutSettingsValidator` rejects a limit that isn't positive at startup.

The framework doesn't check that a named policy exists until the first request to that
endpoint, when it throws. So the sample app's `EndpointRequestTimeoutTests` walks every
endpoint and fails if one names a policy that isn't configured.

## What a timeout does

When the limit passes, the middleware cancels the request's `CancellationToken`, the one every
endpoint binds and passes down to its handler, service and gateway. What happens next depends
on whether the work in progress observes that token:

| The request is … | Outcome |
|---|---|
| waiting on something that observes the token (an `HttpClient` call, a database command about to start) | an `OperationCanceledException` reaches the middleware, which answers **504** with a `ProblemDetails` (title "The request took too long.", plus the usual `instance` and `traceId`) |
| inside a unit-of-work transaction when that happens | rolled back, since the exception leaves the work: see [`Database/README.md`](../Database/README.md) |
| past its last cancellable step | finishes normally; the caller gets the real response, not a 504 |

A timeout can only stop code that checks the token, so for a gateway call the gateway's own
limit is the one that matters:

- **HTTP:** Polly's timeouts on the typed client. Keep the client's total timeout
  (`WeatherOptions.TotalRequestTimeout`, 15s) below the endpoint's limit (20s), so the retries
  finish, or give up, before the request does.
- **SQLite:** Microsoft.Data.Sqlite ignores the token while it waits for a lock. It waits the
  full busy timeout (`Default Timeout=5` in the connection string), then throws "database is
  locked". Keep the request limit (10s) above the busy timeout so the database reports its own
  error, a 503, first.

The response is a 504 even though this service is the server, not a gateway. That is the
framework's default, and the meaning a caller acts on is the same: the request took too long;
try again later.

## Not enforced under a debugger

The middleware does nothing while a debugger is attached, so stepping through code doesn't
time out. To see a timeout locally, run without the debugger (`dotnet run`).

## Files

| File | Purpose |
|---|---|
| `RequestTimeoutSettings.cs` | `RequestTimeoutSettings`, bound from the `RequestTimeouts` section: `Default` and the named `Policies`. |
| `RequestTimeoutSettingsValidator.cs` | Every limit must be greater than zero. |
| `RequestTimeoutExtensions.cs` | `AddConfiguredRequestTimeouts()`: builds the framework's `RequestTimeoutOptions` from the settings (forced at startup by `ValidateOnStart()`), each policy answering 504 with a `ProblemDetails` written through `IProblemDetailsService`. Pair it with `app.UseRequestTimeouts()` after `UseAuthorization()`. |
