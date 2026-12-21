using AspNetDesignPatterns.Api.Features.Weather.Services;

namespace AspNetDesignPatterns.Api.Features.Weather.Forecast;

/// <summary>
/// The API's forecast contract — deliberately decoupled from both the upstream provider's shape
/// and the service's <see cref="WeatherForecast"/>, which <see cref="From"/> maps from.
/// </summary>
public sealed record ForecastResponse(
    double Latitude,
    double Longitude,
    string Timezone,
    IReadOnlyList<DailyForecast> Days)
{
    internal static ForecastResponse From(WeatherForecast forecast) =>
        new(forecast.Latitude, forecast.Longitude, forecast.Timezone, [.. forecast.Days.Select(DailyForecast.From)]);
}

public sealed record DailyForecast(
    DateOnly Date,
    double TemperatureMaxC,
    double TemperatureMinC,
    double PrecipitationMm)
{
    internal static DailyForecast From(ForecastDay day) =>
        new(day.Date, day.TemperatureMaxC, day.TemperatureMinC, day.PrecipitationMm);
}
