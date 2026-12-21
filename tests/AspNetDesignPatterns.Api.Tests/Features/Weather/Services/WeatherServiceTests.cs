using AspNetDesignPatterns.Api.Features.Weather;
using AspNetDesignPatterns.Api.Features.Weather.Services;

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
    public async Task Maps_the_upstream_payload_to_the_service_model()
    {
        // Arrange
        _client.GetForecastAsync(52.5, 13.4, 2, Arg.Any<CancellationToken>()).Returns(new OpenMeteoForecast(
            52.5, 13.4, "UTC",
            new OpenMeteoDaily(
                [new DateOnly(2026, 9, 9), new DateOnly(2026, 9, 10)],
                [20.1, 21.2],
                [10.4, 11.9],
                [0.0, 2.5])));

        // Act
        Result<WeatherForecast> result = await CreateService().GetForecastAsync(52.5, 13.4, 2, CancellationToken.None);

        // Assert
        using (new AssertionScope())
        {
            result.IsSuccess.Should().BeTrue();
            result.Value.Latitude.Should().Be(52.5);
            result.Value.Timezone.Should().Be("UTC");
            result.Value.Days.Should().HaveCount(2);
            result.Value.Days[0].Date.Should().Be(new DateOnly(2026, 9, 9));
            result.Value.Days[0].TemperatureMaxC.Should().Be(20.1);
            result.Value.Days[1].PrecipitationMm.Should().Be(2.5);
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
