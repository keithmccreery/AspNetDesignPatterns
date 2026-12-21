namespace AspNetDesignPatterns.Api.Features.Weather.Services;

/// <summary>
/// The service's forecast: what <see cref="IWeatherService"/> and its client return. Independent of
/// both the provider's JSON shape (mapped inside the open-meteo client) and the API contract
/// (<c>ForecastResponse.From</c> maps from it), so either can change without touching the service.
/// Public only because <c>IWeatherClient</c> is.
/// </summary>
public sealed record WeatherForecast(
    double Latitude,
    double Longitude,
    string Timezone,
    IReadOnlyList<ForecastDay> Days);

/// <summary>One day of a <see cref="WeatherForecast"/>.</summary>
public sealed record ForecastDay(
    DateOnly Date,
    double TemperatureMaxC,
    double TemperatureMinC,
    double PrecipitationMm);
