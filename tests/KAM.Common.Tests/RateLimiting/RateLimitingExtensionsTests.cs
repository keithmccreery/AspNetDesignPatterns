using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.RateLimiting;

using KAM.Common.RateLimiting;

using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

namespace KAM.Common.Tests.RateLimiting;

[TestFixture]
public class RateLimitingExtensionsTests
{
    private static ServiceProvider BuildProvider(RateLimitingSettings settings)
    {
        ServiceCollection services = new();
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(settings));
        services.AddProblemDetails();
        services.AddConfiguredRateLimiting();
        return services.BuildServiceProvider();
    }

    private static DefaultHttpContext Caller(string? subject = null, string? ip = null)
    {
        DefaultHttpContext context = new();
        if (subject is not null)
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, subject)], "Bearer"));
        }

        if (ip is not null)
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        }

        return context;
    }

    [Test]
    public void Rejects_with_429_rather_than_the_frameworks_503()
    {
        // Arrange
        using ServiceProvider provider = BuildProvider(new RateLimitingSettings());

        // Act
        RateLimiterOptions options = provider.GetRequiredService<IOptions<RateLimiterOptions>>().Value;

        // Assert
        using (new AssertionScope())
        {
            options.RejectionStatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
            options.GlobalLimiter.Should().NotBeNull();
            options.OnRejected.Should().NotBeNull();
        }
    }

    [Test]
    public void The_default_limit_counts_each_caller_separately()
    {
        // Arrange
        using ServiceProvider provider = BuildProvider(new RateLimitingSettings
        {
            Default = new SlidingWindowSettings { PermitLimit = 2, Window = TimeSpan.FromMinutes(1) },
        });
        PartitionedRateLimiter<HttpContext> limiter = provider.GetRequiredService<IOptions<RateLimiterOptions>>().Value.GlobalLimiter!;
        DefaultHttpContext alice = Caller(subject: "alice");

        // Act
        bool[] aliceAcquired = [.. Enumerable.Range(0, 3).Select(_ => limiter.AttemptAcquire(alice).IsAcquired)];
        bool bobAcquired = limiter.AttemptAcquire(Caller(subject: "bob")).IsAcquired;

        // Assert
        using (new AssertionScope())
        {
            aliceAcquired.Should().Equal(true, true, false);
            bobAcquired.Should().BeTrue("bob has his own allowance");
        }
    }

    [Test]
    public void An_authenticated_caller_is_identified_by_the_tokens_subject()
    {
        // Arrange & Act
        string key = RateLimitingExtensions.ResolvePartitionKey(Caller(subject: "alice", ip: "203.0.113.7"));

        // Assert
        key.Should().Be("sub:alice");
    }

    [Test]
    public void An_anonymous_caller_is_identified_by_the_client_ip()
    {
        // Arrange & Act
        string key = RateLimitingExtensions.ResolvePartitionKey(Caller(ip: "203.0.113.7"));

        // Assert
        key.Should().Be("ip:203.0.113.7");
    }

    [Test]
    public void A_caller_with_neither_a_subject_nor_an_ip_shares_the_unknown_allowance()
    {
        // Arrange & Act
        string key = RateLimitingExtensions.ResolvePartitionKey(Caller());

        // Assert
        key.Should().Be("ip:unknown");
    }

    private static async Task<(DefaultHttpContext Context, JsonDocument Body)> RejectAsync(
        RateLimitingSettings settings, RateLimiter limiter)
    {
        ServiceProvider provider = BuildProvider(settings);
        RateLimiterOptions options = provider.GetRequiredService<IOptions<RateLimiterOptions>>().Value;
        using RateLimitLease granted = limiter.AttemptAcquire();
        using RateLimitLease rejected = limiter.AttemptAcquire();
        rejected.IsAcquired.Should().BeFalse("the limiter allows one request");

        DefaultHttpContext context = new() { RequestServices = provider };
        context.Response.RegisterForDispose(provider);
        context.Response.Body = new MemoryStream();
        context.Response.StatusCode = options.RejectionStatusCode; // the middleware sets it before OnRejected

        await options.OnRejected!(new OnRejectedContext { HttpContext = context, Lease = rejected }, CancellationToken.None);

        context.Response.Body.Position = 0;
        return (context, await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: CancellationToken.None));
    }

    [Test]
    public async Task A_rejected_request_gets_a_429_problem_details()
    {
        // Arrange
        using SlidingWindowRateLimiter limiter = new(new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 1,
            Window = TimeSpan.FromMinutes(1),
            SegmentsPerWindow = 6,
        });

        // Act
        (DefaultHttpContext context, JsonDocument body) = await RejectAsync(new RateLimitingSettings(), limiter);

        // Assert
        using (body)
        using (new AssertionScope())
        {
            context.Response.ContentType.Should().StartWith("application/problem+json");
            body.RootElement.GetProperty("status").GetInt32().Should().Be(StatusCodes.Status429TooManyRequests);
            body.RootElement.GetProperty("title").GetString().Should().Be(RateLimitingExtensions.RejectionTitle);
        }
    }

    [Test]
    public async Task Retry_after_falls_back_to_one_segment_of_the_shortest_window_when_the_limiter_reports_none()
    {
        // Arrange — on .NET 10 a sliding-window rejection carries no RetryAfter. Shortest
        // segment: the policy's 30s / 3 = 10s, under the default's 60s / 2 = 30s.
        using SlidingWindowRateLimiter limiter = new(new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 1,
            Window = TimeSpan.FromMinutes(1),
            SegmentsPerWindow = 6,
        });
        RateLimitingSettings settings = new()
        {
            Default = new SlidingWindowSettings { Window = TimeSpan.FromSeconds(60), SegmentsPerWindow = 2 },
            Policies = new() { ["Strict"] = new SlidingWindowSettings { Window = TimeSpan.FromSeconds(30), SegmentsPerWindow = 3 } },
        };

        // Act
        (DefaultHttpContext context, JsonDocument body) = await RejectAsync(settings, limiter);

        // Assert
        using (body)
        {
            context.Response.Headers.RetryAfter.ToString().Should().Be("10");
        }
    }

    [Test]
    public async Task Retry_after_uses_the_limiters_own_time_when_it_reports_one()
    {
        // Arrange — a fixed-window limiter does report RetryAfter: the rest of its window
        using FixedWindowRateLimiter limiter = new(new FixedWindowRateLimiterOptions
        {
            PermitLimit = 1,
            Window = TimeSpan.FromMinutes(2),
        });

        // Act
        (DefaultHttpContext context, JsonDocument body) = await RejectAsync(new RateLimitingSettings(), limiter);

        // Assert
        using (body)
        {
            context.Response.Headers.RetryAfter.ToString().Should().Be("120");
        }
    }
}
