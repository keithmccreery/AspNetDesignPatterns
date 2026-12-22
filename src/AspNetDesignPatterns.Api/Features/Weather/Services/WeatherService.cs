using AspNetDesignPatterns.Api.Features.Weather.Services.OpenMeteo;

namespace AspNetDesignPatterns.Api.Features.Weather.Services;

/// <summary>
/// <see cref="IWeatherService"/>: calls the client and turns a <see cref="WeatherClientException"/>
/// into <see cref="WeatherErrors.ProviderUnavailable"/> with <see cref="Result.TryAsync{T, TException}"/>.
/// A pass-through otherwise: the client already returns <see cref="WeatherForecast"/>, and the
/// forecast rules (rounding) are pipeline steps. It still exists, because it's where the
/// client's exceptions stop.
/// </summary>
/// <remarks>
/// Takes no <c>ILogger</c>: on failure it attaches the exception and request context to the
/// <see cref="Error"/> and lets the boundary log it (<c>result.LogOnFailure(logger)</c>).
/// </remarks>
internal sealed class WeatherService : IWeatherService
{
    private readonly IWeatherClient _client;

    public WeatherService(IWeatherClient client) => _client = client;

    public Task<Result<WeatherForecast>> GetForecastAsync(
        double latitude,
        double longitude,
        int days,
        CancellationToken cancellationToken) =>
        Result.TryAsync(
            async () => Result.Success(await _client.GetForecastAsync(latitude, longitude, days, cancellationToken)),
            (WeatherClientException ex) => WeatherErrors.ProviderUnavailable
                .WithException(ex)
                .WithContext(new { Latitude = latitude, Longitude = longitude, Days = days }));
}
