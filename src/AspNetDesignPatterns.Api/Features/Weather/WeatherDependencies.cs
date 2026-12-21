using AspNetDesignPatterns.Api.Features.Weather.Services;

using KAM.Common.DependencyInjection;

namespace AspNetDesignPatterns.Api.Features.Weather;

/// <summary>
/// Weather-feature DI: the service (<see cref="IWeatherService"/>). The open-meteo client and its
/// readiness check register themselves from <c>Services/OpenMeteo/OpenMeteoDependencies</c>.
/// Discovered and invoked by the composition root via <see cref="IDependency"/>.
/// </summary>
internal sealed class WeatherDependencies : IDependency
{
    public void RegisterServices(IServiceCollection services) =>
        services.AddScoped<IWeatherService, WeatherService>();
}
