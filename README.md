# AspNetDesignPatterns

A reference ASP.NET Core **Minimal API** that demonstrates the patterns and standard
practices used on real .NET projects. It starts from the classic "weather" example and is
built to grow: features are vertical slices, cross-cutting concerns live in one place, and
new endpoints are discovered by reflection rather than wired by hand.

> Status: growing. Two feature slices: `Weather` (an upstream HTTP API, every request-side
> pattern) and `Library` (its own SQLite database: Dapper, transactions, cursor paging).

## Tech

| | |
|---|---|
| Runtime | .NET 10 (LTS) |
| Web | ASP.NET Core Minimal APIs, URL-segment API versioning (`Asp.Versioning`) |
| OpenAPI | `Microsoft.AspNetCore.OpenApi` (one doc per version) + [Scalar](https://scalar.com) UI |
| Logging | Serilog → `Microsoft.Extensions.Logging`, with CWE-117 log-injection hardening |
| Validation | FluentValidation (endpoint filter + options validation) |
| Resilience | `Microsoft.Extensions.Http.Resilience` (Polly) — applied to every typed client |
| Auth | JWT bearer + authorization policies |
| Tests | NUnit + AwesomeAssertions + NSubstitute + `WebApplicationFactory` |

## Running it

```bash
# 1. Provide the dev JWT signing key
cp src/AspNetDesignPatterns.Api/.env.example src/AspNetDesignPatterns.Api/.env
#    edit .env and set Jwt__SigningKey to any string >= 32 chars

# 2. Run
dotnet run --project src/AspNetDesignPatterns.Api
```

Then:

- **Scalar UI**: <http://localhost:5139/scalar>
- **OpenAPI doc**: <http://localhost:5139/openapi/v1.json>
- **Health**: <http://localhost:5139/health/live> and <http://localhost:5139/health/ready>
- Get a token: `POST /api/v1/auth/token` with body `{ "subject": "me" }` (Development only)
- Call the feature: `GET /api/v1/weather/forecast?latitude=52.52&longitude=13.40&days=3`
  with header `Authorization: Bearer <token>`

`GET /api/v1/weather/forecast` proxies the public [open-meteo](https://open-meteo.com) API,
so it needs outbound network access; the tests do not.

**Or use the `.http` file**: [`AspNetDesignPatterns.Api.http`](src/AspNetDesignPatterns.Api/AspNetDesignPatterns.Api.http)
has all of the above as ready-to-run requests (Visual Studio, VS Code + REST Client, and Rider
all support `.http` files natively) — the token request is named so the forecast request can
reuse its response directly, no copy-pasting a bearer token by hand.
[`http-client.env.json`](src/AspNetDesignPatterns.Api/http-client.env.json) switches the
target host between `Local` and `Azure` (once deployed — see the Versioning + CI pattern row
below); your editor's environment picker selects which one a request runs against. The
dev-token request only succeeds against a host running in the Development environment, by
design (`DevTokenEndpoint` is Development-only), so it'll 404 against an `Azure` host running
as anything else.

**Deploying**: the app binds no port in code — the platform's own setting wins
(`ASPNETCORE_HTTP_PORTS`, which the .NET container images default to `8080`; App Service sets its
own). Behind a TLS-terminating proxy (App Service, a load balancer) also set
`ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`, so the request's original scheme and client IP survive
the hop (otherwise logs and redirects see the proxy's).

**Optional — view traces/logs/metrics**: `docker compose up -d` runs a local .NET Aspire
Dashboard at <http://localhost:18888>; the app's OTLP export already points at it by default.
Skip this step entirely and the app runs identically — see [`Telemetry/`](src/KAM.Common/Telemetry).

## Testing

```bash
dotnet test
```

Unit tests cover the shared primitives (their own project,
`KAM.Common.Tests`, with the data-access pieces run against real in-memory SQLite) and each
slice's handlers and validators — `Library`'s against a real in-memory database with the
slice's own schema. Integration tests (`tests/…/Integration`) boot the real app in memory with a
fake `IWeatherClient` and an in-memory library database, assert status codes and `ProblemDetails` bodies, and prove the two
projects' reflection scans actually discover each other's types (`ReflectionRegistrationTests`
— the two-assembly split's one real failure mode, see
[`KAM.Common/README.md`](src/KAM.Common/README.md)).
Architecture tests (`tests/…/Architecture`) enforce the conventions themselves — see its
README.

## Code quality

`dotnet build` runs the .NET analyzers plus Roslynator, Meziantou, StyleCop, AsyncFixer,
IDisposableAnalyzers, VS Threading and ErrorProne.NET. Compiler warnings are errors; the
third-party analyzer diagnostics are **advisory by default** (`dotnet_analyzer_diagnostic.severity
= suggestion` in `.editorconfig`) and promoted to `warning` per rule as they're adopted.

```bash
dotnet format --verify-no-changes          # style + whitespace, gated in CI
dotnet format analyzers --severity info     # see the advisory analyzer backlog
```

**CI** (`.github/workflows/build.yml`, manually runnable too): a `debug` job builds + tests +
runs both format gates; a separate `release` job builds `--configuration Release` — which
[`AspNetDesignPatterns.slnx`](AspNetDesignPatterns.slnx) restricts to the two `src/` projects
only (tests are excluded from that configuration entirely). Nothing is published from the
Release build yet.

## Solution layout

Two projects on the `src/` side, split so the reusable half can never (even by accident)
reach into the app that hosts it — see
[`KAM.Common/README.md`](src/KAM.Common/README.md)
for why, and what that boundary actually cost when it was introduced.

```
Directory.Build.props / Directory.Packages.props   shared build settings + central package versions
version.json                           Nerdbank.GitVersioning config — see Directory.Build.props
.github/workflows/build.yml            CI: Debug build+test+format, separate Release-build-only job
src/AspNetDesignPatterns.Api/          the host — depends on the project below, never the other way
  Program.cs                 banner-organized composition root: .env, ProblemDetails, JSON,
                             Serilog, versioning + OpenAPI, auth, then the reflection scans
  GlobalUsings.cs
  AspNetDesignPatterns.Api.http / http-client.env.json   ready-to-run requests, Local/Azure envs
  Features/                  one folder per vertical slice (endpoint + handler + service + …)
    Weather/                 see Features/Weather/README.md (upstream HTTP API, pipeline)
    Library/                 see Features/Library/README.md (SQLite + Dapper, unit of work, cursor paging)
src/KAM.Common/             reusable, no reference to the project above — see its own README
  DependencyInjection/       reflection-registration conventions — see DependencyInjection/README.md
  Authentication/ Authorization/ Cors/ RateLimiting/ RequestTimeouts/
  Results/ Pipeline/ FluentValidations/ Logging/
  OpenApi/ HealthChecks/ Telemetry/ Database/ Pagination/  cross-cutting building blocks,
                             one top-level folder per concern (each has its own README.md)
tests/AspNetDesignPatterns.Api.Tests/  tests AspNetDesignPatterns.Api (+ the two wired together)
  GlobalTestSetup.cs         [SetUpFixture] owning the one shared WebApplicationFactory
  TestSupport/               shared test doubles (StubHttpMessageHandler, LibraryTestDatabase)
  Features/ Integration/     — mirrors the src layout; Integration/ also proves the two
                             projects' reflection scans actually find each other's types
  Architecture/              NetArchTest rules that enforce the conventions — see its README
tests/KAM.Common.Tests/     tests KAM.Common in isolation — mirrors its layout exactly
  TestSupport/               shared test doubles (FakeHostEnvironment, ManageEnvironmentVariables, InMemorySqliteDatabase)
```

Every shared service has a focused unit-test file mirroring its folder, and a `README.md`
next to the code. `src/KAM.Common/README.md` and `DependencyInjection/README.md` index them.

## Patterns — where to look

| Pattern | What it does | Start here |
|---|---|---|
| **Minimal APIs, vertical slices** | Each feature owns its endpoint, handler, DTOs, service and validator under `Features/<Name>/`. | [`Features/Weather/`](src/AspNetDesignPatterns.Api/Features/Weather) |
| **Reflection-based registration** | One assembly scan each for `IEndpoint`, `ISettings`, `IRequestHandler<,>`, `IPipelineStep<>`; `IDependency` modules contribute anything convention can't. No central file to edit per feature — every scan takes the assemblies explicitly, so it works across the `KAM.Common` / `AspNetDesignPatterns.Api` project boundary too. | [`DependencyInjection/`](src/KAM.Common/DependencyInjection) |
| **`IRequestHandler<TReq,TRes>`** | Endpoints are thin HTTP adapters; behaviour lives in a handler resolved from DI. | [`DependencyInjection/RequestHandlers/IRequestHandler.cs`](src/KAM.Common/DependencyInjection/RequestHandlers/IRequestHandler.cs), [`Features/Weather/Forecast/GetForecastHandler.cs`](src/AspNetDesignPatterns.Api/Features/Weather/Forecast/GetForecastHandler.cs) |
| **Layered slice: handler → service → gateway** | Every slice has the same layers, named by role: the handler maps to the API contract, the `I<Name>Service` owns the rules, the transaction and exception → `Error`, and the gateway (`I<Name>Client` for HTTP, `I<Name>Repository` for a database) does one call per method and may throw. An architecture test keeps handlers off the gateway. | [`Features/Weather/Services/WeatherService.cs`](src/AspNetDesignPatterns.Api/Features/Weather/Services/WeatherService.cs), [`Features/Library/Services/LibraryService.cs`](src/AspNetDesignPatterns.Api/Features/Library/Services/LibraryService.cs) |
| **`Result` / `Result<T>`** | Every layer from Services up returns a result instead of throwing; only the gateway (a `…Client` or `…Repository`) throws, and its service catches with `Result.TryAsync`. `Error` carries a category, and optionally the originating exception + a logging context. | [`Results/Result.cs`](src/KAM.Common/Results/Result.cs), [`Error.cs`](src/KAM.Common/Results/Error.cs) |
| **Railway-oriented composition** | `Map` / `Bind` / `Ensure` / `Tap` chain fallible steps — sync and async (`…Async` overloads for `Task<Result>` inputs and async projections). `ResultUtilities` aggregates several results (`Combine`, `CombineAll`, `FirstSuccess`). | [`ResultExtensions.cs`](src/KAM.Common/Results/ResultExtensions.cs) + [`.Async.cs`](src/KAM.Common/Results/ResultExtensions.Async.cs), [`ResultUtilities.cs`](src/KAM.Common/Results/ResultUtilities.cs) |
| **Result logging** | `result.LogOnFailure(logger).ToHttpResult()` — one call logs the outcome with the error's exception + context; services don't take an `ILogger`. | [`Results/ResultLoggingExtensions.cs`](src/KAM.Common/Results/ResultLoggingExtensions.cs) |
| **`ProblemDetails` on errors** | One mapping from `Error` → status code → RFC 9457 body; endpoints just call `result.ToHttpResult()`. Same shape the global handler produces. | [`Results/ResultHttpExtensions.cs`](src/KAM.Common/Results/ResultHttpExtensions.cs) |
| **Global exception handler** | `IExceptionHandler` + `IProblemDetailsService` turns anything uncaught into a 500 `ProblemDetails` with a trace id. | [`DependencyInjection/ExceptionHandling/GlobalExceptionHandler.cs`](src/KAM.Common/DependencyInjection/ExceptionHandling/GlobalExceptionHandler.cs) |
| **Pipeline pattern** | Middleware-style: each `IPipelineStep<TContext>` gets a `next` delegate — it can short-circuit, or run code after the rest of the chain. Composed per use case via `IPipelineFactory`. | [`Pipeline/`](src/KAM.Common/Pipeline), [`Features/Weather/Forecast/ForecastPipeline.cs`](src/AspNetDesignPatterns.Api/Features/Weather/Forecast/ForecastPipeline.cs) |
| **Unit of Work (ADO.NET + Dapper)** | One connection and transaction per request; the service draws the boundary with `ExecuteInTransactionAsync`, which **commits a successful `Result` and rolls back a failed one** — so a rule that fails after a write needs no compensating code. Provider- and mapper-agnostic; the slice uses SQLite + Dapper. | [`Database/`](src/KAM.Common/Database), [`Features/Library/Services/LibraryService.cs`](src/AspNetDesignPatterns.Api/Features/Library/Services/LibraryService.cs) |
| **Cursor (keyset) pagination** | `limit` + an opaque `cursor` (the last row's sort key, JSON → base64url); the query seeks `WHERE (title, id) > (…)`, constant-cost at any depth and stable under inserts. Shared validator turns a bad cursor into a 400. Offset paging documented as the alternative. | [`Pagination/`](src/KAM.Common/Pagination), [`Features/Library/`](src/AspNetDesignPatterns.Api/Features/Library) |
| **Full-text search (SQLite FTS5)** | A trigram FTS5 index over title and author, kept in sync by triggers: matches anywhere in a word, ignoring case and accents, as a filter under the usual keyset order. Searches need 3+ characters; the README lists the size and speed trade-offs. | [`Features/Library/Services/LibraryDatabase/Schema/003_books_search.sql`](src/AspNetDesignPatterns.Api/Features/Library/Services/LibraryDatabase/Schema/003_books_search.sql), [`Features/Library/README.md#search`](src/AspNetDesignPatterns.Api/Features/Library/README.md#search) |
| **Strongly typed ids** | `BookId` / `LoanId` (`readonly record struct`s) so a loan id can't be passed where a book id belongs. Plain integers on the wire (URLs, JSON, OpenAPI); parsed once at the edge by `TryParse`; typed through every layer inside, with a Dapper handler at the database. | [`Features/Library/LibraryIds.cs`](src/AspNetDesignPatterns.Api/Features/Library/LibraryIds.cs), [`Features/Library/README.md#strongly-typed-ids`](src/AspNetDesignPatterns.Api/Features/Library/README.md#strongly-typed-ids) |
| **Schema migrations** | Numbered `.sql` scripts embedded in the slice, applied once at startup (each in its own transaction, recorded in `schema_versions`) by a provider-agnostic runner — no EF Core, no DbUp. | [`Database/SqlScriptMigrator.cs`](src/KAM.Common/Database/SqlScriptMigrator.cs), [`Features/Library/Services/LibraryDatabase/Schema/`](src/AspNetDesignPatterns.Api/Features/Library/Services/LibraryDatabase/Schema) |
| **FluentValidation** | An endpoint filter validates the request model at the HTTP edge; `ValidateAsResult` validates inside a service/pipeline step and returns a `Result`. | [`FluentValidations/ValidationFilter.cs`](src/KAM.Common/FluentValidations/ValidationFilter.cs), [`ValidationResultExtensions.cs`](src/KAM.Common/FluentValidations/ValidationResultExtensions.cs) |
| **Self-registering settings** | `SettingsBase<T>` + `ISettingsSection` binds a settings class to its own `Section` (a `static abstract` member, so a missing one is a build error) and validates on startup — FluentValidation if a validator is registered, else DataAnnotations, chosen when validation runs so registration order doesn't matter. | [`DependencyInjection/Settings/SettingsBase.cs`](src/KAM.Common/DependencyInjection/Settings/SettingsBase.cs), [`WeatherOptions.cs`](src/AspNetDesignPatterns.Api/Features/Weather/WeatherOptions.cs) (FluentValidation), [`Authentication/JwtOptions.cs`](src/KAM.Common/Authentication/JwtOptions.cs) (DataAnnotations) |
| **Serilog → ILogger** | Config from `appsettings.json`; request logging; the app only ever depends on `ILogger<T>`. | `Program.cs` (`AddSerilog`) |
| **Log-injection hardening (CWE-117)** | A Serilog enricher strips CR/LF from every scalar log property, globally. | [`Logging/ControlCharacterSanitizingEnricher.cs`](src/KAM.Common/Logging/ControlCharacterSanitizingEnricher.cs), [`LogSanitizer.cs`](src/KAM.Common/Logging/LogSanitizer.cs) |
| **OpenAPI + Scalar + versioning** | `AddApiVersioning().AddOpenApi()` produces one document per API version; a transformer adds the JWT scheme; the document is served outside Production and Scalar renders it in Development — both anonymous. | `Program.cs`, [`OpenApi/OpenApiExtensions.cs`](src/KAM.Common/OpenApi/OpenApiExtensions.cs) |
| **System.Text.Json** | One configuration (`ConfigureJsonSerializer`) applied to the framework's Minimal API instance, and that same instance registered as the `JsonSerializerOptions` everything else injects. | `Program.cs` (`ConfigureJsonSerializer`) |
| **HttpClient + Polly** | `ConfigureHttpClientDefaults(... AddStandardResilienceHandler())` gives every typed client retry / circuit-breaker / timeout. | `Program.cs`, [`Features/Weather/Services/OpenMeteo/OpenMeteoDependencies.cs`](src/AspNetDesignPatterns.Api/Features/Weather/Services/OpenMeteo/OpenMeteoDependencies.cs) |
| **`.env` files** | `DotNetEnv` loads `.env` into environment variables before configuration is built. | `Program.cs`, [`.env.example`](src/AspNetDesignPatterns.Api/.env.example) |
| **AuthN (JWT bearer)** | Bearer token validation configured from `JwtOptions` (issuer/audience/lifetime toggles, clock skew, claim-type overrides), `JwtBearerEvents` logging, a Development-only dev-token endpoint (with its own request validator). | [`Authentication/`](src/KAM.Common/Authentication) |
| **AuthZ (config-driven policies)** | Named authorization policies — required scopes/roles/claims, plus custom requirements — defined in `appsettings.json`, not hardcoded C#; scopes checked via a space-delimited-claim-aware helper so it works against a real IdP, not just this app's own tokens; a **deny-by-default fallback policy**; a worked custom `IAuthorizationRequirement` example (`ValidClientIdRequirement`). | [`Authorization/`](src/KAM.Common/Authorization) |
| **CORS** | A single named policy configured from `appsettings.json`; `"*"` means "any" for headers/methods (not a literal value), and a `"*"` origin can't combine with credentials — both enforced at startup, not as a runtime browser surprise. | [`Cors/`](src/KAM.Common/Cors) |
| **Rate limiting** | A sliding-window limit per caller (the token's `sub`, else the client IP) on every endpoint, plus stricter named limits, from `appsettings.json`; over the limit → 429 `ProblemDetails` with `Retry-After`. Health probes are exempt. | [`RateLimiting/`](src/KAM.Common/RateLimiting) |
| **Request timeouts** | A default time limit for every endpoint plus named per-endpoint limits, from `appsettings.json`; a request that runs over has its `CancellationToken` cancelled and gets a 504 `ProblemDetails`. Each gateway's own timeout is kept inside the endpoint's limit. | [`RequestTimeouts/`](src/KAM.Common/RequestTimeouts) |
| **Health checks** | `/health/live` (no checks) and `/health/ready` (checks tagged `ready`), split by intent, with a small custom JSON writer that hides descriptions/exception messages in Production. Checks self-register from the owning slice and cache anything that calls out over the network, since the routes are anonymous. | [`HealthChecks/`](src/KAM.Common/HealthChecks), [`Features/Weather/Services/OpenMeteo/WeatherProviderHealthCheck.cs`](src/AspNetDesignPatterns.Api/Features/Weather/Services/OpenMeteo/WeatherProviderHealthCheck.cs) |
| **DI graph validation** | `UseDefaultServiceProvider(ValidateOnBuild = true, ValidateScopes = true)` — startup fails on a mis-wired or captive dependency. | `Program.cs` |
| **OpenTelemetry (traces + metrics + logs)** | ASP.NET Core + `HttpClient` instrumentation and the runtime's built-in `System.Runtime` meter, exported via OTLP; Serilog gains one more sink so logs are correlated to the same traces; a shared `ActivitySource` gives one span per `Pipeline<TContext>` step. Fails silently (dropped batches, nothing thrown) with no collector running — verified live. `docker compose up -d` runs a local .NET Aspire Dashboard to view it all. | [`Telemetry/`](src/KAM.Common/Telemetry), [`docker-compose.yml`](docker-compose.yml) |
| **Architecture tests** | The conventions enforced as tests: services return `Result`, only clients throw, no cross-feature dependencies, role types named + sealed (NetArchTest, static analysis) — plus every mapped endpoint declares an explicit auth intent, and the OpenAPI/Scalar exposure gating holds (built against a real host, since that's invisible to static analysis). | [`tests/…/Architecture/`](tests/AspNetDesignPatterns.Api.Tests/Architecture) |
| **Versioning + CI** | Nerdbank.GitVersioning stamps `AssemblyVersion`/`AssemblyInformationalVersion` from git height + commit — no version to bump by hand. GitHub Actions runs a Debug build+test+format job and a separate Release-build-only job (manually runnable via `workflow_dispatch` too). | [`version.json`](version.json), [`.github/workflows/build.yml`](.github/workflows/build.yml) |

For a narrated walk-through of how a single request touches all of the above, read
**[`Features/Weather/README.md`](src/AspNetDesignPatterns.Api/Features/Weather/README.md)** —
it is also the template for adding a new feature slice.

## License

[MIT](LICENSE)
