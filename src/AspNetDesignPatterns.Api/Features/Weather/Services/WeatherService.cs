namespace AspNetDesignPatterns.Api.Features.Weather.Services;

/// <summary>
/// <see cref="IWeatherService"/>: calls the client, maps the upstream shape to <see cref="WeatherForecast"/>,
/// and turns a <see cref="WeatherClientException"/> into
/// <see cref="WeatherErrors.ProviderUnavailable"/> with <see cref="Result.TryAsync{T, TException}"/>.
/// </summary>
/// <remarks>
/// Takes no <c>ILogger</c>: on failure it attaches the exception and request context to the
/// <see cref="Error"/> and lets the boundary log it (<c>result.LogOnFailure(logger)</c>).
/// </remarks>
internal sealed class WeatherService(IWeatherClient client) : IWeatherService
{
    public Task<Result<WeatherForecast>> GetForecastAsync(
        double latitude,
        double longitude,
        int days,
        CancellationToken cancellationToken) =>
        Result.TryAsync(
            async () => Result.Success(Map(await client.GetForecastAsync(latitude, longitude, days, cancellationToken))),
            (WeatherClientException ex) => WeatherErrors.ProviderUnavailable
                .WithException(ex)
                .WithContext(new { Latitude = latitude, Longitude = longitude, Days = days }));

    private static WeatherForecast Map(OpenMeteoForecast upstream)
    {
        // Non-null by IWeatherClient's contract -- the client throws rather than return one without.
        OpenMeteoDaily daily = upstream.Daily!;
        List<ForecastDay> days = daily.Time
            .Select((date, i) => new ForecastDay(
                date,
                daily.TemperatureMax[i],
                daily.TemperatureMin[i],
                daily.PrecipitationSum[i]))
            .ToList();

        return new WeatherForecast(upstream.Latitude, upstream.Longitude, upstream.Timezone, days);
    }
}
