using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AspNetDesignPatterns.Api.Tests.Integration;

/// <summary>
/// An endpoint names its request-timeout policy in code (<c>.WithRequestTimeout("name")</c>), but
/// the policy itself comes from configuration. A name with no matching config entry isn't caught
/// at startup: the framework throws on the first request to that endpoint. This walks the running
/// app's endpoints and requires every named policy to exist.
/// </summary>
[TestFixture]
public class EndpointRequestTimeoutTests
{
    [Test]
    public void Every_request_timeout_policy_an_endpoint_names_is_configured()
    {
        // Arrange
        IServiceProvider services = GlobalTestSetup.Factory.Services;
        RequestTimeoutOptions options = services.GetRequiredService<IOptions<RequestTimeoutOptions>>().Value;
        IReadOnlyList<(string? Route, string Policy)> named = [.. services
            .GetRequiredService<EndpointDataSource>()
            .Endpoints
            .OfType<RouteEndpoint>()
            .Select(endpoint => (endpoint.RoutePattern.RawText, endpoint.Metadata.GetMetadata<RequestTimeoutAttribute>()?.PolicyName))
            .Where(endpoint => endpoint.PolicyName is not null)
            .Select(endpoint => (endpoint.RawText, endpoint.PolicyName!))];

        // Act
        IEnumerable<string> missing = named
            .Where(endpoint => !options.Policies.ContainsKey(endpoint.Policy))
            .Select(endpoint => $"{endpoint.Route} -> {endpoint.Policy}");

        // Assert
        named.Should().NotBeEmpty("otherwise this test is checking nothing");
        missing.Should().BeEmpty("every policy named by .WithRequestTimeout(...) needs a RequestTimeouts:Policies entry");
    }
}
