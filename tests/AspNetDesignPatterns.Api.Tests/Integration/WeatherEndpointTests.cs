using System.Net;
using System.Net.Http.Json;

using AspNetDesignPatterns.Api.Features.Weather;
using AspNetDesignPatterns.Api.Features.Weather.Forecast;
using AspNetDesignPatterns.Api.Features.Weather.Services;
using AspNetDesignPatterns.Api.Features.Weather.Services.OpenMeteo;

using KAM.Common.RateLimiting;
using KAM.Common.RequestTimeouts;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using NSubstitute;
using NSubstitute.ClearExtensions;
using NSubstitute.ExceptionExtensions;

namespace AspNetDesignPatterns.Api.Tests.Integration;

[TestFixture]
public class WeatherEndpointTests
{
    private const string VALID_ROUTE = "/api/v1/weather/forecast?latitude=52.5&longitude=13.4&days=2";

    private static ApiFactory Factory => GlobalTestSetup.Factory;

    [SetUp]
    public void ResetSubstitute() => Factory.WeatherClient.ClearSubstitute();

    [Test]
    public async Task Returns_401_without_a_token()
    {
        // Arrange & Act
        HttpResponseMessage response = await Factory.CreateClient().GetAsync(VALID_ROUTE);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task Returns_the_mapped_forecast_with_a_valid_token()
    {
        // Arrange
        Factory.WeatherClient.GetForecastAsync(default, default, default, default).ReturnsForAnyArgs(
            new WeatherForecast(52.5, 13.4, "UTC",
            [
                new ForecastDay(new DateOnly(2026, 9, 9), 20.44, 11.2, 0.0),
                new ForecastDay(new DateOnly(2026, 9, 10), 19.51, 10.8, 1.0),
            ]));

        // Act
        HttpClient client = await Factory.CreateAuthenticatedClientAsync();
        ForecastResponse? forecast = await client.GetFromJsonAsync<ForecastResponse>(VALID_ROUTE);

        // Assert
        forecast.Should().NotBeNull();
        forecast!.Days.Should().HaveCount(2);
        forecast.Days[0].TemperatureMaxC.Should().Be(20.4); // rounded by the pipeline
    }

    [Test]
    public async Task Returns_400_problem_details_for_an_out_of_range_parameter()
    {
        // Arrange
        HttpClient client = await Factory.CreateAuthenticatedClientAsync();

        // Act
        HttpResponseMessage response = await client.GetAsync("/api/v1/weather/forecast?latitude=999&longitude=13.4&days=2");
        HttpValidationProblemDetails? problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        problem!.Errors.Should().ContainKey("Latitude");
    }

    [Test]
    public async Task Returns_502_problem_details_when_the_provider_throws()
    {
        // Arrange
        Factory.WeatherClient.GetForecastAsync(default, default, default, default)
            .ThrowsAsyncForAnyArgs(new WeatherClientException("down", new HttpRequestException()));

        // Act
        HttpClient client = await Factory.CreateAuthenticatedClientAsync();

        HttpResponseMessage response = await client.GetAsync(VALID_ROUTE);
        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();

        // Assert
        using (new AssertionScope())
        {
            response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
            problem!.Extensions.Should().ContainKey("errorCode").And.ContainKey("traceId");
            problem.Instance.Should().Be("/api/v1/weather/forecast", "RFC 9457: a URI reference, not \"GET /path\"");
        }
    }

    [Test]
    public async Task Returns_504_problem_details_when_the_request_runs_past_its_timeout()
    {
        // Arrange — open-meteo never answers: the call only ends when the request's token is
        // cancelled. Bounded at 30s, so the test fails instead of hanging if the timeout never fires
        // (it doesn't while a debugger is attached).
        Factory.WeatherClient.GetForecastAsync(default, default, default, default).ReturnsForAnyArgs(async call =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), call.Arg<CancellationToken>());
            return new WeatherForecast(52.5, 13.4, "UTC", []);
        });
        HttpClient client = await Factory.CreateAuthenticatedClientAsync();

        // Act
        HttpResponseMessage response = await client.GetAsync(VALID_ROUTE);
        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();

        // Assert
        using (new AssertionScope())
        {
            response.StatusCode.Should().Be(HttpStatusCode.GatewayTimeout);
            problem!.Title.Should().Be(RequestTimeoutExtensions.TimeoutTitle);
            problem.Extensions.Should().ContainKey("traceId");
            problem.Instance.Should().Be("/api/v1/weather/forecast");
        }
    }

    [Test]
    public async Task Returns_429_problem_details_once_a_caller_uses_up_the_forecast_limit()
    {
        // Arrange — its own subject, so no other test's requests count against this allowance
        Factory.WeatherClient.GetForecastAsync(default, default, default, default)
            .ReturnsForAnyArgs(new WeatherForecast(52.5, 13.4, "UTC", []));
        HttpClient client = await Factory.CreateAuthenticatedClientAsync($"rate-limit-{Guid.NewGuid():N}");
        int limit = Factory.Services.GetRequiredService<IOptions<RateLimitingSettings>>()
            .Value.Policies[WeatherRateLimits.WeatherForecast].PermitLimit;

        // Act
        HttpStatusCode[] allowed = new HttpStatusCode[limit];
        for (int i = 0; i < limit; i++)
        {
            using HttpResponseMessage ok = await client.GetAsync(VALID_ROUTE);
            allowed[i] = ok.StatusCode;
        }

        HttpResponseMessage response = await client.GetAsync(VALID_ROUTE);
        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();

        // Assert
        using (new AssertionScope())
        {
            allowed.Should().AllBeEquivalentTo(HttpStatusCode.OK);
            response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter!.Delta.Should().BePositive();
            problem!.Title.Should().Be(RateLimitingExtensions.RejectionTitle);
            problem.Extensions.Should().ContainKey("traceId");
        }
    }
}
