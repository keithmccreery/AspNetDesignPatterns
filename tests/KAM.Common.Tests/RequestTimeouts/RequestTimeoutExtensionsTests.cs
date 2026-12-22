using System.Text.Json;

using KAM.Common.RequestTimeouts;

using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace KAM.Common.Tests.RequestTimeouts;

[TestFixture]
public class RequestTimeoutExtensionsTests
{
    private static ServiceProvider BuildProvider(RequestTimeoutSettings settings)
    {
        ServiceCollection services = new();
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(settings));
        services.AddProblemDetails();
        services.AddConfiguredRequestTimeouts();
        return services.BuildServiceProvider();
    }

    [Test]
    public void Builds_the_default_and_every_named_policy_from_settings()
    {
        // Arrange
        using ServiceProvider provider = BuildProvider(new RequestTimeoutSettings
        {
            Default = TimeSpan.FromSeconds(10),
            Policies = new() { ["Slow"] = TimeSpan.FromSeconds(20) },
        });

        // Act
        RequestTimeoutOptions options = provider.GetRequiredService<IOptions<RequestTimeoutOptions>>().Value;

        // Assert
        using (new AssertionScope())
        {
            options.DefaultPolicy!.Timeout.Should().Be(TimeSpan.FromSeconds(10));
            options.DefaultPolicy.TimeoutStatusCode.Should().Be(StatusCodes.Status504GatewayTimeout);
            options.Policies.Should().ContainKey("Slow");
            options.Policies["Slow"].Timeout.Should().Be(TimeSpan.FromSeconds(20));
            options.Policies["Slow"].TimeoutStatusCode.Should().Be(StatusCodes.Status504GatewayTimeout);
        }
    }

    [Test]
    public async Task A_timed_out_request_is_answered_with_a_504_problem_details()
    {
        // Arrange — the middleware sets the status code, then calls WriteTimeoutResponse
        using ServiceProvider provider = BuildProvider(new RequestTimeoutSettings());
        RequestTimeoutPolicy policy = provider.GetRequiredService<IOptions<RequestTimeoutOptions>>().Value.DefaultPolicy!;
        DefaultHttpContext context = new() { RequestServices = provider };
        context.Response.Body = new MemoryStream();
        context.Response.StatusCode = StatusCodes.Status504GatewayTimeout;

        // Act
        await policy.WriteTimeoutResponse!(context);

        // Assert
        context.Response.Body.Position = 0;
        using JsonDocument body = await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: CancellationToken.None);
        using (new AssertionScope())
        {
            context.Response.ContentType.Should().StartWith("application/problem+json");
            body.RootElement.GetProperty("status").GetInt32().Should().Be(StatusCodes.Status504GatewayTimeout);
            body.RootElement.GetProperty("title").GetString().Should().Be(RequestTimeoutExtensions.TimeoutTitle);
        }
    }
}
