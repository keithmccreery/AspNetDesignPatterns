namespace AspNetDesignPatterns.Api.Features.Weather;

/// <summary>
/// The Weather slice's rate-limit policy names. Each limit is set in configuration
/// (<c>RateLimiting:Policies:&lt;name&gt;</c> in <c>appsettings.json</c>), not here: this is only
/// the name the endpoint and the config agree on, as with <see cref="WeatherTimeouts"/>.
/// </summary>
internal static class WeatherRateLimits
{
    /// <summary>
    /// The forecast endpoint's limit, stricter than the default because every call spends the
    /// open-meteo quota this app shares across all its callers.
    /// </summary>
    public const string WeatherForecast = "WeatherForecast";
}
