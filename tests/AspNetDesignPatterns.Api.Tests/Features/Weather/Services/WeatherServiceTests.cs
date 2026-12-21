using AspNetDesignPatterns.Api.Features.Weather;
using AspNetDesignPatterns.Api.Features.Weather.Services;
using AspNetDesignPatterns.Api.Features.Weather.Services.OpenMeteo;

using KAM.Common.Results;

using NSubstitute;
using NSubstitute.ClearExtensions;
using NSubstitute.ExceptionExtensions;

namespace AspNetDesignPatterns.Api.Tests.Features.Weather.Services;

[TestFixture]
public class WeatherServiceTests
{
    private readonly IWeatherClient _client = Substitute.For<IWeatherClient>();

    private WeatherService CreateService() => new(_client);

    [SetUp]
    public void Reset() => _client.ClearSubstitute();

    [Test]
    public async Task Returns_the_clients_forecast_for_the_requested_location()
    {
        // Arrange — the client does the provider mapping (see OpenMeteoWeatherClientTests), so
        // the service hands its forecast through unchanged.
        WeatherForecast forecast = new(52.5, 13.4, "UTC", [new ForecastDay(new DateOnly(2026, 9, 9), 20.1, 10.4, 0.0)]);
        _client.GetForecastAsync(52.5, 13.4, 2, Arg.Any<CancellationToken>()).Returns(forecast);

        // Act
        Result<WeatherForecast> result = await CreateService().GetForecastAsync(52.5, 13.4, 2, CancellationToken.None);

        // Assert
        using (new AssertionScope())
        {
            result.IsSuccess.Should().BeTrue();
            result.Value.Should().BeSameAs(forecast);
        }
    }

    [Test]
    public async Task Converts_a_client_exception_into_an_upstream_error()
    {
        // Arrange
        _client.GetForecastAsync(default, default, default, default)
            .ThrowsAsyncForAnyArgs(new WeatherClientException("boom", new HttpRequestException()));

        // Act
        Result<WeatherForecast> result = await CreateService().GetForecastAsync(52.5, 13.4, 2, CancellationToken.None);

        // Assert
        using (new AssertionScope())
        {
            result.IsFailure.Should().BeTrue();
            result.Error.Type.Should().Be(ErrorType.Upstream);
            result.Error.Code.Should().Be(WeatherErrors.ProviderUnavailable.Code);
            result.Error.Exception.Should().BeOfType<WeatherClientException>();
            result.Error.Context.Should().NotBeNull();
        }
    }
}
