# CLAUDE.md

Guidance for Claude Code when working in this repository.

## What this is

A **reference** ASP.NET Core Minimal API (`.NET 10`) that demonstrates the patterns and
standard practices used on real projects. It is meant to be read and copied from, so clarity
and consistency matter more than cleverness. It grows one vertical-slice feature at a time;
`Weather` is the reference slice that exercises every request-side pattern; `Library` is the
data slice (SQLite + Dapper, unit of work, cursor paging).

## Commands

```bash
dotnet build                                  # Debug (default): all 4 projects; compiler warnings are errors
dotnet build --configuration Release          # Release: only the 2 src projects -- see below
dotnet test                                   # NUnit, both test projects (incl. NetArchTest arch rules)
dotnet format --verify-no-changes             # style + whitespace gate (CI)
dotnet format                                 # apply style fixes
dotnet run --project src/AspNetDesignPatterns.Api   # needs src/.../.env (copy .env.example)

# single test
dotnet test --filter "FullyQualifiedName~ResultCompositionTests"
```

**Release excludes both test projects** — `AspNetDesignPatterns.slnx` marks
`AspNetDesignPatterns.Api.Tests`/`KAM.Common.Tests` `Build="false"` for the Release solution
configuration (any platform), so `dotnet build -c Release` restores and builds only the two
`src/` projects — no test-only packages (NUnit, NSubstitute, …) even get restored. Tests only
ever run against the Debug build (`dotnet test` defaults to Debug); there's no `dotnet test -c
Release`. This is also why CI (`.github/workflows/build.yml`) has separate `debug` (build + test
+ format gates) and `release` (build only, nothing published yet) jobs rather than one that
tries to do both configurations in a single build.

**Versioning**: Nerdbank.GitVersioning (`version.json` at the repo root, wired into every
project via `Directory.Build.props`) stamps `AssemblyVersion`/`AssemblyInformationalVersion`
from git height + commit — no version to bump by hand anywhere. `TelemetryExtensions.
ResolveServiceVersion` reads exactly this value. `dotnet tool restore && dotnet nbgv
get-version` shows the computed version locally (the local tool manifest is
`.config/dotnet-tools.json`); CI's `release` job prints it the same way.

Running the app: copy `src/AspNetDesignPatterns.Api/.env.example` → `.env`, set
`Jwt__SigningKey` (≥32 chars). Scalar UI at `/scalar`, OpenAPI at `/openapi/v1.json`,
probes at `/health/live` + `/health/ready`.
`GET /api/v1/weather/forecast` proxies the live open-meteo API (needs network); tests fake it.
`/api/v1/library/*` uses `library.db` in the content root (git-ignored), created and seeded on
first run — delete it to start over; tests use in-memory SQLite.
Optional: `docker compose up -d` runs a local OTLP collector (.NET Aspire Dashboard,
`localhost:18888`) for traces/logs/metrics — the app runs identically without it (see
`KAM.Common/Telemetry/README.md`).

## Architecture

- **Two projects.** `AspNetDesignPatterns.Api` is the host: `Program.cs` and `Features/`.
  `KAM.Common` is everything reusable — `DependencyInjection/`, `Authentication/`, `Results/`,
  `Pipeline/`, and the rest of the cross-cutting folders below — with **no reference back to
  the host**, on purpose: it's meant to be reused on real projects, not just this sample (see
  its README for why it's named `KAM.Common` and not something tied to the sample app). `Api`
  takes a `ProjectReference` on `KAM.Common`; never the other way round.
- **Vertical slices** under `Features/<Name>/` (in `AspNetDesignPatterns.Api`) — each owns its
  endpoint, request+validator, response DTO, handler, service, client or repository, options,
  pipeline steps. Inside a slice, one sub-folder per **resource** (`Library/Books/`,
  `Library/Loans/`, `Weather/Forecast/`) holds its endpoints, handlers, requests and responses.
  **`Services/`** holds the slice's services (`I<Name>Service` + implementation) and the models
  that cross the service boundary (`BookRow`, cursors, `WeatherForecast`): what handlers and
  steps use. Beneath it, one sub-folder per **gateway, named for the system it talks to, not
  the technology** (`Services/LibraryDatabase/`, `Services/OpenMeteo/`) holds the gateway
  interface, its implementation, the provider's own DTOs, its plumbing and health check, and its
  own `IDependency` module (`LibraryDatabaseDependencies`, `OpenMeteoDependencies`) — so moving
  the Library to Postgres, or Weather to another provider, changes only that sub-folder.
  Slice-wide types (`<Name>Errors`, options, authorization, the slice's `IDependency`, shared
  ids) stay at the slice root. **Namespaces follow the folders, in both projects — never
  suppress IDE0130.** The one exception is `KAM.Common`'s `IServiceCollection` registration
  extensions (`AddEndpoints()`, `AddPipeline()`, `AddUnitOfWork()`, …), which declare
  `Microsoft.Extensions.DependencyInjection` with IDE0130 suppressed and a reason, the
  framework's own convention so `Add…` shows up on `IServiceCollection` without a `using`.
- **Cross-cutting building blocks** (in `KAM.Common`) — one top-level folder per concern
  (`Results/`, `Pipeline/`, `Authentication/`, `Authorization/`, `Cors/`, `RateLimiting/`, `RequestTimeouts/`, `HealthChecks/`,
  `OpenApi/`, `Logging/`, `FluentValidations/`, `Telemetry/`,
  `Database/`, `Pagination/`),
  each with a README. Infrastructure that is genuinely cross-cutting (auth, CORS, OpenAPI,
  health checks, telemetry, rate limiting, request timeouts) *is* wired in `Program.cs`; only *feature* registration goes
  through the reflection scans / `IDependency`. A type a reflection scan needs to see from
  `Program.cs` but that should stay `internal` gets its own registration extension (e.g.
  `AddGlobalExceptionHandler()`) rather than being made `public` just to be nameable across
  the project boundary.
- **`Authentication/` vs `Authorization/`** — deliberately separate, and deliberately named to
  say so (not the ambiguous "Auth"): `Authentication/` is who the caller is (JWT bearer
  validation, the dev-token endpoint); `Authorization/` is what they can do, expressed as
  **config-driven policies** (`appsettings.json`, not hardcoded C#) so adding or tightening a
  policy doesn't need a redeploy. Both are wired in `Program.cs` (`AddJwtAuth()` then
  `AddPolicyDrivenAuthorization()`). See `Authorization/README.md` for a real bug this
  surfaced: a policy *name* containing `:` doesn't survive `IConfiguration` binding (`:` is its
  own path separator), so policy names and OAuth2 scope values (which use `:` freely) must stay
  separate constants (e.g. `WeatherPolicies` / `WeatherScopes` in
  `Features/Weather/WeatherAuthorization.cs`). Those constants belong to the feature slice,
  never `KAM.Common` — the library holds the mechanism, the app owns its policies and scopes
  (dev-token scopes come from `Jwt:DevTokenScopes` in `appsettings.Development.json`).
- **`DependencyInjection/`** (in `KAM.Common`) — the reflection-registration conventions, one
  folder per concern (`Endpoints/`, `Settings/`, `Dependencies/`, `RequestHandlers/`,
  `ExceptionHandling/`) — see its README. **Every scan takes an explicit
  `params Assembly[]`, and `Program.cs` always passes both projects' assemblies** — a type
  can live in either one, and the zero-argument default (`Assembly.GetCallingAssembly()`)
  only sees the assembly that called it. Missing this is a real, silent failure mode (a
  settings/endpoint/handler/dependency/step in the assembly *not* passed is never discovered,
  with no error at startup) — extend the array in `Program.cs`, don't rely on the default,
  if a third assembly is ever added.
- **Request flow and layer names** — the same four layers in every slice, named by role:

  | Layer | Name | Returns | Owns |
  |---|---|---|---|
  | Endpoint | `<Verb><Noun>Endpoint` | `IResult` | HTTP binding, auth, validation |
  | Handler | `<Verb><Noun>Handler` (`IRequestHandler<TReq,TRes>`) | `Result<TResponse>` | the use case: maps to response DTOs, cursors, an optional `Pipeline<TContext>` |
  | Service | `I<Name>Service` / `<Name>Service` | `Result<T>` | business rules, the order of gateway calls, the transaction (`IUnitOfWork`), gateway exception → `Error` |
  | Gateway | `I<Name>Client` (HTTP/SDK) or `I<Name>Repository` (database) | plain values / `null` | one external call or one database operation per method; **may throw** |

  `Weather` is endpoint → handler → pipeline → `IWeatherService` → `IWeatherClient`; `Library`
  is endpoint → handler → `ILibraryService` → `ILibraryRepository` (Dapper over `IUnitOfWork`).
  A service method may be a pass-through; it still exists, because it's where exceptions stop.
  A service takes plain values and returns its own model (Library's `BookRow`/`LoanRow`,
  Weather's `WeatherForecast`), never the endpoint's request or response types — the handler
  maps to the response DTO through the DTO's `internal static From(model)` (e.g.
  `BookResponse.From(BookRow)`), so the dependency points from the API contract to the service
  model, never back (enforced by an architecture test, which also covers the models in
  `Services/`).
  **A service uses exactly one gateway.** Work that spans gateways is composed above the
  services — a pipeline step per service, or an outbox for side effects — never by one service
  calling two. The gateway returns the service's model, so a provider's own shape (e.g.
  `OpenMeteoForecast`) never leaves its sub-folder.
  Handlers and pipeline steps never touch a client, repository or `IUnitOfWork`, and nothing
  outside `Services/` reaches into a gateway sub-folder (all enforced by architecture tests).
- **`Program.cs`** is a deliberately flat, banner-organized composition root — **do not**
  extract it into `AddApiServices()` helpers. Feature/Shared registration is already
  factored out into the reflection scans.

## Non-negotiable conventions

1. **`Result` / `Result<T>` above the gateway layer.** Only a `…Client` or `…Repository`
   throws. The service catches what its gateway throws with `Result.TryAsync(work, (TException
   ex) => <Name>Errors.X.WithException(ex))` — one place per service, not a try/catch per method —
   so handlers never see an exception. See `KAM.Common/Results/README.md`.
2. **Endpoints return `ProblemDetails`** via `result.ToHttpResult()` — never a bespoke error
   shape.
3. **Each feature defines its errors once, in `Features/<Name>/<Name>Errors.cs`** — an
   `internal static class` of `public static readonly Error` fields built with the categorized
   factories (`Error.NotFound(...)`, `Error.Upstream(...)`, …, never `new Error(...)`, whose
   type defaults to `Failure` → 500). Codes are `<Feature>.<Reason>` (e.g.
   `Weather.ProviderUnavailable`) and are API contract: they reach the client in
   `ProblemDetails` and are what logs and tests match on, so no inline code strings at call
   sites, in tests either. `Error` is immutable, so attach per-call detail with
   `.WithException(ex)` / `.WithContext(...)` on the shared instance. See
   `Features/Weather/WeatherErrors.cs`.
4. **No new registration in `Program.cs` per feature.** Add an `IEndpoint`, `IRequestHandler`,
   `SettingsBase<T>`, `IPipelineStep<>`, or an `IDependency` module — the scans pick it up.
5. **Settings** = `class XOptions : SettingsBase<XOptions>, ISettingsSection` with
   `public static string Section` (a missing `Section` is a build error). It
   self-registers, binds, and validates on startup (FluentValidation if a validator exists,
   else DataAnnotations).
6. **Secrets** come from `.env` (`Jwt__SigningKey`), never a committed `appsettings.json`.
7. **`ILogger<T>` only** — Serilog is the implementation detail. Services generally take no
   logger; they attach context to the `Error` and the boundary calls `result.LogOnFailure(logger)`.
8. **Untrusted strings in logs**: the `ControlCharacterSanitizingEnricher` handles top-level
   scalars globally; don't put raw user input inside destructured (`{@obj}`) log payloads.
9. **Every mapped endpoint declares its auth intent explicitly** — `.RequireAuthorization(...)`
   or `.AllowAnonymous()`, never neither. Enforced twice: `EndpointAuthorizationTests`
   (`tests/…/Integration/`) fails the build if one doesn't, and `FallbackPolicy` denies by
   default at runtime as the backstop if that test is ever bypassed.

## Dependencies

Prefer a type already in the BCL / ASP.NET Core shared framework over a new NuGet package
when it solves the same problem — e.g. `Microsoft.AspNetCore.WebUtilities.QueryHelpers` for a
query string rather than Flurl, `IMemoryCache` rather than a hand-rolled cache. Reach for a
third-party package when it's genuinely the standard tool for the job (FluentValidation,
Polly, NetArchTest, OpenTelemetry), not by default — and even then, check what the framework
already emits for free first: ASP.NET Core and `HttpClient` produce `Activity` spans natively
(OpenTelemetry's SDK packages just export what's already there), and the runtime publishes its
own `System.Runtime` meter (enabled with `AddMeter`, no instrumentation package), so
`Telemetry/` only adds code for the handful of custom spans nothing else would emit. This matters more as the repo grows into cloud-provider SDKs — check the
framework first.

## Style (enforced by `.editorconfig` + `dotnet format`)

- File-scoped namespaces, always braces, explicit types everywhere — **never `var`** (the
  analyzer rule is advisory, but the codebase has zero `var`; use target-typed `new()` when
  the type is on the left). For a `throws`-assertion lambda use `Func<T>`, not `Action`, so
  the constructed instance is still "used" (avoids CA1806).
- **Prefer standard constructors over primary constructors** — team preference; classic
  constructors with explicit fields for new code. Existing primary constructors are not
  flagged and needn't be rewritten just to comply.
- Non-public `const` → `SCREAMING_CASE`; `public const` → PascalCase (BCL convention).
- Trailing newline on every file.
- Test names: `Method_under_test_expected_behaviour` (underscores OK in test project).

## Analyzers

`Directory.Build.props` adds Roslynator, Meziantou, StyleCop, AsyncFixer,
IDisposableAnalyzers, VS Threading, ErrorProne.NET. Baseline is `suggestion`
(`dotnet_analyzer_diagnostic.severity` in `.editorconfig`); specific high-signal rules are
promoted to `warning`. Promote more as the codebase adopts them — don't silence to make a
build pass without understanding the rule.

Promoted to `warning` (see the `.editorconfig` block for the full list): the AsyncFixer /
VSTHRD async-correctness set, `MA0040`/`MA0079` (flow the `CancellationToken`), `MA0002`
(explicit `StringComparer`), `MA0076` (no implicit culture `ToString`), and `VSTHRD200`
(`Async` suffix). `VSTHRD200`, `MA0002`, `MA0076` are turned back off in the test-project
override block — a test name is a sentence, and test fixtures use invariant literals. The
same block also silences the XML-doc completeness/style family (`RCS1141`, `SA1611`,
`SA1623`, `MA0219`, …) since test types aren't public API. `IDE0058` is off globally
(fluent `.Should()` / DI chains, all noise). The build and
`dotnet format analyzers --severity warn` are both expected to be clean.

## Tests

- **NUnit** + AwesomeAssertions + NSubstitute. `AwesomeAssertions` is the free
  FluentAssertions fork; `NSubstitute` (not Moq).
- Test tree mirrors `src/`. Every shared service has a focused unit-test file.
- Every test body is sectioned with `// Arrange`, `// Act`, `// Assert` comments, in that
  order. Fuse the labels when the steps fuse: `// Arrange & Act`, `// Act & Assert`, or
  `// Arrange & Act & Assert` for a single fluent line.
- Integration tests: one shared `ApiFactory` owned by `GlobalTestSetup` (`[SetUpFixture]`)
  — Serilog's two-stage init freezes the static logger on host build, so a single host keeps
  it deterministic. It gives the app a private in-memory SQLite database (kept alive for the
  run), which the app migrates and seeds at startup; tests sharing it use their own member
  (`sub`) and put back any copy they borrow.
- Database code is tested against **real in-memory SQLite**, not mocked `DbConnection`s:
  rollbacks, constraints and SQL are the behavior under test.
- **Two test projects**, mirroring the two src projects — `AspNetDesignPatterns.Api.Tests`
  references `AspNetDesignPatterns.Api` (and transitively `KAM.Common`); `KAM.Common.Tests`
  references only `KAM.Common`, never the host, for the same reason `KAM.Common` doesn't
  reference the host. Each has its own `TestSupport/` — `StubHttpMessageHandler` and
  `LibraryTestDatabase` in the Api one; `FakeHostEnvironment`, `ManageEnvironmentVariables` and
  `InMemorySqliteDatabase` in the KAM.Common one — split by
  which project's tests actually use them, not duplicated.
- `tests/…/Architecture/` (in `AspNetDesignPatterns.Api.Tests`) enforces the conventions in
  this file with NetArchTest (services return `Result`, only clients throw, no cross-feature
  deps, role types named + sealed) over the `AspNetDesignPatterns.Api` assembly only — it
  can't see into `.Shared` without its own `Types.InAssembly` query, and none currently do.
  A failing arch test may mean the rule is too strict — fix whichever is at fault; if a rule
  can't avoid false positives (or, as happened when `Shared`/`DependencyInjection` moved to
  their own project, becomes impossible to even express meaningfully), delete it with a
  comment. See its README. Rules that need a running host rather than static analysis (every
  endpoint declares an auth intent; the OpenAPI/Scalar exposure gating) live as ordinary tests
  next to what they check instead.

## When adding a feature

Copy the shape of `Features/Weather/` (external API) or `Features/Library/` (database) and its
README. Add the pieces (request+validator, response, handler, endpoint, `<Name>Errors`,
`I<Name>Service` + gateway, an `IDependency` registering them, and — if needed —
`SettingsBase<T>` / pipeline steps), plus a matching test folder. Nothing else to wire.
