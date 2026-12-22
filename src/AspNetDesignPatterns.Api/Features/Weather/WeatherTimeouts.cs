namespace AspNetDesignPatterns.Api.Features.Weather;

/// <summary>
/// The Weather slice's request-timeout policy names. Each limit is set in configuration
/// (<c>RequestTimeouts:Policies:&lt;name&gt;</c> in <c>appsettings.json</c>), not here: this is
/// only the name the endpoint and the config agree on, as with <see cref="WeatherPolicies"/>.
/// </summary>
internal static class WeatherTimeouts
{
    /// <summary>
    /// The forecast endpoint's limit. Longer than the default because it waits on open-meteo,
    /// and longer than <see cref="WeatherOptions.TotalRequestTimeout"/> so the client's own
    /// retries finish, or give up, before the request does.
    /// </summary>
    public const string WeatherForecast = "WeatherForecast";
}
