using AspNetDesignPatterns.Api.Features.Weather.Services;

using KAM.Common.DependencyInjection;
using KAM.Common.Pipeline;

namespace AspNetDesignPatterns.Api.Features.Weather.Forecast;

/// <summary>
/// Orchestrates the forecast request by composing a <see cref="ForecastContext"/> pipeline
/// (fetch → round) and running it, then mapping the service's <see cref="WeatherForecast"/> to
/// the API's <see cref="ForecastResponse"/>.
/// </summary>
internal sealed class GetForecastHandler : IRequestHandler<GetForecastRequest, ForecastResponse>
{
    private readonly IPipelineFactory _pipelineFactory;

    public GetForecastHandler(IPipelineFactory pipelineFactory) => _pipelineFactory = pipelineFactory;

    public async Task<Result<ForecastResponse>> HandleAsync(
        GetForecastRequest request,
        CancellationToken cancellationToken)
    {
        ForecastContext context = new(request);

        Pipeline<ForecastContext> pipeline = _pipelineFactory.CreateBuilder<ForecastContext>()
            .Use<FetchForecastStep>()
            .Use<RoundTemperaturesStep>()
            .Build();

        Result result = await pipeline.ExecuteAsync(context, cancellationToken);

        // The pipeline returns a plain Result (steps share ForecastContext, not a return value),
        // so the failure is re-wrapped as a Result<ForecastResponse> and the forecast is read
        // back off the context.
        if (result.IsFailure)
        {
            return Result.Failure<ForecastResponse>(result.Error);
        }

        // Success with no Forecast means a step returned success without setting it -- a bug in
        // this pipeline, so a 500, never a 200 with an empty body.
        if (context.Forecast is null)
        {
            return Result.Failure<ForecastResponse>(WeatherErrors.NoResponse);
        }

        return Result.Success(ToResponse(context.Forecast));
    }

    // The handler owns the API contract, so the service's model is mapped to it here, not in the
    // service: the response can change shape without the service knowing.
    private static ForecastResponse ToResponse(WeatherForecast forecast) =>
        new(
            forecast.Latitude,
            forecast.Longitude,
            forecast.Timezone,
            [.. forecast.Days.Select(day => new DailyForecast(
                day.Date,
                day.TemperatureMaxC,
                day.TemperatureMinC,
                day.PrecipitationMm))]);
}
