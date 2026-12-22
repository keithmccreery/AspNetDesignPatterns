using KAM.Common.FluentValidations;

namespace AspNetDesignPatterns.Api.Features.Weather.Forecast;

/// <summary>
/// <c>GET /weather/forecast</c>. A thin HTTP adapter: bind + validate the request, delegate
/// to the handler, translate the <c>Result</c> to an HTTP response.
/// </summary>
internal sealed class GetForecastEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/weather/forecast", async (
                [AsParameters] GetForecastRequest request,
                IRequestHandler<GetForecastRequest, ForecastResponse> handler,
                ILogger<GetForecastEndpoint> logger,
                CancellationToken cancellationToken) =>
            {
                // Async Result chain: run the handler, log on failure, translate to HTTP —
                // all without an intermediate `await` or an `if`.
                return await handler.HandleAsync(request, cancellationToken)
                    .LogOnFailureAsync(logger, operation: "GetWeatherForecast")
                    .ToHttpResultAsync();
            })
            .WithName("GetWeatherForecast")
            .WithTags("Weather")
            .WithSummary("Get a daily weather forecast for a set of coordinates.")
            .RequireAuthorization(WeatherPolicies.Read)
            .ValidateRequest<GetForecastRequest>()
            .RequireRateLimiting(WeatherRateLimits.WeatherForecast)
            .Produces<ForecastResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden) // authenticated, but missing the policy's scope
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status500InternalServerError) // WeatherErrors.NoResponse, or an unhandled exception
            .ProducesProblem(StatusCodes.Status504GatewayTimeout)
            // Last: it returns IEndpointConventionBuilder, which ValidateRequest/Produces don't extend.
            .WithRequestTimeout(WeatherTimeouts.WeatherForecast);
    }
}
