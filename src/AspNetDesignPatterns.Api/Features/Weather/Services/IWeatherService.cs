using AspNetDesignPatterns.Api.Features.Weather.Services.OpenMeteo;

namespace AspNetDesignPatterns.Api.Features.Weather.Services;

/// <summary>
/// The Weather slice's service layer: the first layer above <see cref="IWeatherClient"/>. Turns
/// what the client does (a value or a <see cref="WeatherClientException"/>) into a
/// <see cref="Result{T}"/>, so nothing above it handles exceptions. Takes plain values and returns
/// its own <see cref="WeatherForecast"/>, never the API's request or response types.
/// </summary>
internal interface IWeatherService
{
    /// <summary>
    /// The forecast for a location, or <see cref="WeatherErrors.ProviderUnavailable"/> when the
    /// provider fails.
    /// </summary>
    Task<Result<WeatherForecast>> GetForecastAsync(
        double latitude,
        double longitude,
        int days,
        CancellationToken cancellationToken);
}
