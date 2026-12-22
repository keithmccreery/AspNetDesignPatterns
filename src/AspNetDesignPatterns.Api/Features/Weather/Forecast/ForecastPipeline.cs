using AspNetDesignPatterns.Api.Features.Weather.Services;

using KAM.Common.Pipeline;

namespace AspNetDesignPatterns.Api.Features.Weather.Forecast;

/// <summary>
/// Mutable state threaded through the forecast pipeline. Steps read <see cref="Request"/>
/// and progressively populate <see cref="Forecast"/>, the service's model; the handler maps it
/// to the API's <see cref="ForecastResponse"/> once the pipeline is done.
/// </summary>
internal sealed class ForecastContext
{
    public ForecastContext(GetForecastRequest request) => Request = request;

    public GetForecastRequest Request { get; }

    public WeatherForecast? Forecast { get; set; }
}

/// <summary>Core: call the service and stash its forecast on the context.</summary>
internal sealed class FetchForecastStep : IPipelineStep<ForecastContext>
{
    private readonly IWeatherService _service;

    public FetchForecastStep(IWeatherService service) => _service = service;

    public async Task<Result> ExecuteAsync(
        ForecastContext context,
        Func<CancellationToken, Task<Result>> next,
        CancellationToken cancellationToken)
    {
        GetForecastRequest request = context.Request;
        Result<WeatherForecast> result = await _service.GetForecastAsync(
            request.Latitude, request.Longitude, request.Days, cancellationToken);
        if (result.IsFailure)
        {
            return Result.Failure(result.Error);
        }

        context.Forecast = result.Value;
        return await next(cancellationToken);
    }
}

/// <summary>Post-process: runs <em>after</em> the rest of the pipeline, rounding temperatures.</summary>
internal sealed class RoundTemperaturesStep : IPipelineStep<ForecastContext>
{
    public async Task<Result> ExecuteAsync(
        ForecastContext context,
        Func<CancellationToken, Task<Result>> next,
        CancellationToken cancellationToken)
    {
        Result result = await next(cancellationToken);
        if (result.IsFailure || context.Forecast is not { } forecast)
        {
            return result;
        }

        List<ForecastDay> rounded = forecast.Days
            .Select(d => d with
            {
                TemperatureMaxC = Math.Round(d.TemperatureMaxC, 1),
                TemperatureMinC = Math.Round(d.TemperatureMinC, 1),
            })
            .ToList();

        context.Forecast = forecast with { Days = rounded };
        return result;
    }
}
