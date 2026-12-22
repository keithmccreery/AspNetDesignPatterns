using KAM.Common.RateLimiting;

using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AspNetDesignPatterns.Api.Tests.Integration;

/// <summary>
/// Rate-limit wiring that only shows up in the running app's endpoint metadata: every policy an
/// endpoint names is configured (the framework otherwise throws on the first request to that
/// endpoint), and the health probes are never limited.
/// </summary>
[TestFixture]
public class EndpointRateLimitingTests
{
    private static IReadOnlyList<RouteEndpoint> Endpoints => [.. GlobalTestSetup.Factory.Services
        .GetRequiredService<EndpointDataSource>()
        .Endpoints
        .OfType<RouteEndpoint>()];

    [Test]
    public void Every_rate_limit_policy_an_endpoint_names_is_configured()
    {
        // Arrange
        RateLimitingSettings settings = GlobalTestSetup.Factory.Services
            .GetRequiredService<IOptions<RateLimitingSettings>>().Value;
        IReadOnlyList<(string? Route, string Policy)> named = [.. Endpoints
            .Select(endpoint => (endpoint.RoutePattern.RawText, endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName))
            .Where(endpoint => endpoint.PolicyName is not null)
            .Select(endpoint => (endpoint.RawText, endpoint.PolicyName!))];

        // Act
        IEnumerable<string> missing = named
            .Where(endpoint => !settings.Policies.ContainsKey(endpoint.Policy))
            .Select(endpoint => $"{endpoint.Route} -> {endpoint.Policy}");

        // Assert
        named.Should().NotBeEmpty("otherwise this test is checking nothing");
        missing.Should().BeEmpty("every policy named by .RequireRateLimiting(...) needs a RateLimiting:Policies entry");
    }

    [Test]
    public void The_health_probes_are_never_rate_limited()
    {
        // Arrange & Act
        IReadOnlyList<RouteEndpoint> probes = [.. Endpoints
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/health/", StringComparison.Ordinal) == true)];

        // Assert
        probes.Should().HaveCount(2);
        probes.Should().OnlyContain(endpoint => endpoint.Metadata.GetMetadata<DisableRateLimitingAttribute>() != null);
    }
}
