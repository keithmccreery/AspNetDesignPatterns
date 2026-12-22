using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace AspNetDesignPatterns.Api.Tests.Integration;

/// <summary>
/// Every endpoint must declare its auth intent: <c>.RequireAuthorization(...)</c> or
/// <c>.AllowAnonymous()</c>. Nothing at the type level can see which one a given
/// <c>MapEndpoint</c> called; it only shows up in the endpoint metadata built at startup. So
/// this walks the real, running app's endpoints and fails if one declares neither.
/// The fallback policy (<c>Authorization:EnableFallbackPolicy</c>, on by default) is the
/// runtime backstop: an endpoint that declares neither requires the default policy, so it fails
/// closed. This test is what catches the missing line before it ships, rather than leaving the
/// endpoint to whatever the fallback happens to be.
/// </summary>
[TestFixture]
public class EndpointAuthorizationTests
{
    [Test]
    public void Every_mapped_endpoint_declares_an_explicit_authorization_or_anonymous_intent()
    {
        // Arrange
        IReadOnlyList<RouteEndpoint> endpoints = [.. GlobalTestSetup.Factory.Services
            .GetRequiredService<EndpointDataSource>()
            .Endpoints
            .OfType<RouteEndpoint>()];

        // Act
        IEnumerable<string?> undeclared = endpoints
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAuthorizeData>() is null
                             && endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .Select(endpoint => endpoint.RoutePattern.RawText);

        // Assert
        endpoints.Should().NotBeEmpty("otherwise this test is checking nothing");
        undeclared.Should().BeEmpty("every endpoint must call .RequireAuthorization(...) or .AllowAnonymous() explicitly");
    }
}
