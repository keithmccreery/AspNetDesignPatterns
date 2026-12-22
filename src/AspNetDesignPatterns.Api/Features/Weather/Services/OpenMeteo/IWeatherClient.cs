namespace AspNetDesignPatterns.Api.Features.Weather.Services.OpenMeteo;

/// <summary>
/// Low-level access to the upstream weather provider. This is the one layer that is allowed
/// to <em>throw</em>: transport and deserialization failures surface as
/// <see cref="WeatherClientException"/>, which <see cref="WeatherService"/> converts to a
/// <c>Result</c>. Returns the service's own <see cref="WeatherForecast"/>: the provider's JSON
/// shape (<c>OpenMeteoForecast</c>) never leaves this folder, so another provider is another
/// implementation of this interface, not a change to the service.
/// </summary>
public interface IWeatherClient
{
    /// <returns>The forecast, one <see cref="ForecastDay"/> per requested day.</returns>
    /// <exception cref="WeatherClientException">The upstream call failed, or returned an unusable payload.</exception>
    Task<WeatherForecast> GetForecastAsync(
        double latitude,
        double longitude,
        int days,
        CancellationToken cancellationToken);
}

/// <summary>
/// Raised when the upstream weather provider cannot be reached, rejects the request, or returns
/// an unusable payload.
/// </summary>
public sealed class WeatherClientException : Exception
{
    /// <param name="message">What went wrong.</param>
    /// <param name="innerException">
    /// The originating transport/deserialization failure when there is one; a structurally
    /// invalid-but-parseable payload (no, mismatched or missing daily arrays) has none, so it is
    /// optional.
    /// </param>
    public WeatherClientException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
