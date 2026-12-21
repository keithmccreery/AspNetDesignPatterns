namespace AspNetDesignPatterns.Api.Features.Weather.Services;

/// <summary>
/// The service's forecast: what <see cref="IWeatherService"/> returns. Independent of both the
/// upstream shape (<see cref="OpenMeteoForecast"/>) and the API contract (<c>ForecastResponse</c>,
/// which the handler maps to), so either can change without touching the service.
/// </summary>
internal sealed record WeatherForecast(
    double Latitude,
    double Longitude,
    string Timezone,
    IReadOnlyList<ForecastDay> Days);

/// <summary>One day of a <see cref="WeatherForecast"/>.</summary>
internal sealed record ForecastDay(
    DateOnly Date,
    double TemperatureMaxC,
    double TemperatureMinC,
    double PrecipitationMm);
