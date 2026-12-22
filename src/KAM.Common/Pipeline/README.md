# Pipeline

A **middleware-style** pipeline for sequential work over a shared, mutable context. Each step
receives a `next` delegate, so a step can run code *before* and *after* the rest of the
chain, short-circuit by not calling `next`, or fail by returning `Result.Failure`.

## Files

| File | Type | Purpose |
|---|---|---|
| `IPipelineStep.cs` | `IPipelineStep<TContext>` | One step: `Task<Result> ExecuteAsync(TContext, Func<CancellationToken, Task<Result>> next, CancellationToken)`. |
| `Pipeline.cs` | `Pipeline<TContext>` | Holds an ordered list of step **types**, resolves each from DI at execution time, and runs the chain. Stops at the first failure or the first step that doesn't call `next`. Checks the `CancellationToken` before each step. `Use<TStep>()` is `internal` — composing happens through `IPipelineBuilder<TContext>`, so a caller holding the built pipeline can't mutate its chain. |
| `IPipelineBuilder.cs` / `PipelineBuilder.cs` | fluent builder | `.Use<TStep>()` … `.Build()`. |
| `IPipelineFactory.cs` / `PipelineFactory.cs` | `IPipelineFactory` | `factory.CreateBuilder<TContext>()`. Inject this into a handler. |
| `PipelineServiceCollectionExtensions.cs` | registration | `AddPipeline()` registers the factory (scoped); `AddPipelineSteps(assemblies…)` reflection-registers every concrete `IPipelineStep<>` (scoped, `TryAddScoped` so a repeat scan doesn't double-register). Both are called once in `Program.cs`. |

## Usage

```csharp
// context: state threaded through the steps
internal sealed class ForecastContext
{
    public ForecastContext(GetForecastRequest request) => Request = request;

    public GetForecastRequest Request { get; }
    public WeatherForecast? Forecast { get; set; }   // the service's model, not the API response
}

// a gate step: don't call next -> the rest of the chain is skipped. (Illustrative: a check
// that needs a service, like a quota. A rule on the request's own fields belongs in its
// FluentValidation validator instead, so every 400 has the same shape.)
internal sealed class QuotaGateStep : IPipelineStep<ForecastContext>
{
    private readonly IQuotaService _quotas;

    public QuotaGateStep(IQuotaService quotas) => _quotas = quotas;

    public async Task<Result> ExecuteAsync(ForecastContext ctx, Func<CancellationToken, Task<Result>> next, CancellationToken ct)
        => await _quotas.HasRemainingAsync(ct)
            ? await next(ct)
            : Result.Failure(WeatherErrors.QuotaExceeded);   // defined once, in the slice's <Name>Errors
}

// a post-processing step: run AFTER the rest of the chain
internal sealed class RoundStep : IPipelineStep<ForecastContext>
{
    public async Task<Result> ExecuteAsync(ForecastContext ctx, Func<CancellationToken, Task<Result>> next, CancellationToken ct)
    {
        Result result = await next(ct);
        if (result.IsSuccess) ctx.Forecast = Round(ctx.Forecast!);
        return result;
    }
}

// handler: compose per use case
internal sealed class GetForecastHandler : IRequestHandler<GetForecastRequest, ForecastResponse>
{
    private readonly IPipelineFactory _pipelineFactory;

    public GetForecastHandler(IPipelineFactory pipelineFactory) => _pipelineFactory = pipelineFactory;

    public async Task<Result<ForecastResponse>> HandleAsync(GetForecastRequest request, CancellationToken ct)
    {
        ForecastContext ctx = new(request);
        Pipeline<ForecastContext> pipeline = _pipelineFactory.CreateBuilder<ForecastContext>()
            .Use<QuotaGateStep>()
            .Use<FetchStep>()
            .Use<RoundStep>()
            .Build();

        Result result = await pipeline.ExecuteAsync(ctx, ct);
        return result.IsFailure ? Result.Failure<ForecastResponse>(result.Error) : ForecastResponse.From(ctx.Forecast!);
    }
}
```

## Notes

- Steps are registered **scoped**, and so is `IPipelineFactory` — the pipeline resolves steps
  from the active request scope, so a step can safely depend on scoped services
  (`DbContext`, request-scoped state).
- Ordering is the order of `.Use<>()` calls, not an attribute.
- `Build()` returns an **immutable snapshot** — `Use<>()` on the builder afterwards only affects
  pipelines built later.
- Each step's `next` is bound to that step's position: calling it twice (a retry step) runs the
  rest of the chain twice, it never skips steps.
- **Spans:** each step gets one. A failed `Result` sets `ActivityStatusCode.Error` + an
  `error.type` tag (the error code) **only on the step it originated in**; steps that just pass
  the same failure along stay `Unset`. An exception is recorded (`AddException`) once, on the
  step that threw. So a trace points at where things went wrong, not at every enclosing step.

## Tests

`tests/KAM.Common.Tests/Pipeline/` — `PipelineTests` (wrap order, short-circuit, unwind on failure,
cancellation, empty pipeline), `PipelineRegistrationTests` (`AddPipeline` / `AddPipelineSteps`
reflection discovery, builder composition).
