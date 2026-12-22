using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;

using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

namespace KAM.Common.RateLimiting;

/// <summary>
/// Registers the framework's rate limiter from <see cref="RateLimitingSettings"/>: one
/// sliding-window limit per caller for every endpoint, plus every named policy. A rejected
/// request is answered at once (nothing is queued) with a 429 <c>ProblemDetails</c> and a
/// <c>Retry-After</c> header.
/// </summary>
public static class RateLimitingExtensions
{
    /// <summary>The title of the <c>ProblemDetails</c> a rejected request is answered with.</summary>
    public const string RejectionTitle = "Too many requests.";

    /// <summary>
    /// Registers <c>AddRateLimiter()</c> and configures <see cref="RateLimiterOptions"/> lazily
    /// from <see cref="RateLimitingSettings"/>, so options validation (<c>ValidateOnStart</c>)
    /// still governs whether the app is allowed to start. Pair it with <c>app.UseRateLimiter()</c>,
    /// after <c>UseAuthorization()</c>, so the caller is known when the limit is chosen.
    /// </summary>
    public static IServiceCollection AddConfiguredRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(_ => { });

        services.AddOptions<RateLimiterOptions>()
            .Configure<IOptions<RateLimitingSettings>>((options, settingsAccessor) =>
            {
                RateLimitingSettings settings = settingsAccessor.Value;

                // The framework's default is 503, which tells the caller the server is down
                // rather than that they're sending too much.
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

                // .NET 10's sliding-window limiter doesn't report when a rejected caller's
                // requests free up (it reports RetryAfter from .NET 11). Until then, Retry-After
                // falls back to the earliest moment any could: one segment of the shortest window.
                TimeSpan earliestRelease = settings.Policies.Values
                    .Append(settings.Default)
                    .Min(limit => limit.Window / limit.SegmentsPerWindow);
                options.OnRejected = (context, _) => WriteRejectionAsync(context, earliestRelease);

                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(
                    context => CreatePartition(context, settings.Default));

                foreach ((string name, SlidingWindowSettings policy) in settings.Policies)
                {
                    options.AddPolicy(name, context => CreatePartition(context, policy));
                }
            })
            // Forces the Configure<> callback to run at startup rather than on the first
            // request, the same guarantee every SettingsBase<T> makes.
            .ValidateOnStart();

        return services;
    }

    /// <summary>
    /// Who a request counts against: the token's <c>sub</c> when the caller is authenticated, so
    /// each user has their own allowance, otherwise the client IP. Behind a proxy that IP is the
    /// proxy's unless forwarded headers are enabled (see this folder's README).
    /// </summary>
    internal static string ResolvePartitionKey(HttpContext context) =>
        context.User.Identity?.IsAuthenticated == true
        && context.User.FindFirstValue(JwtRegisteredClaimNames.Sub) is { Length: > 0 } subject
            ? $"sub:{subject}"
            : $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";

    private static RateLimitPartition<string> CreatePartition(HttpContext context, SlidingWindowSettings limit) =>
        RateLimitPartition.GetSlidingWindowLimiter(
            ResolvePartitionKey(context),
            _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = limit.PermitLimit,
                Window = limit.Window,
                SegmentsPerWindow = limit.SegmentsPerWindow,
                // Reject at once: a queued request holds the server while it waits, and the
                // wait eats into its own request timeout.
                QueueLimit = 0,
            });

    // Written through IProblemDetailsService, not by hand, so the response gets the same
    // "instance" and "traceId" as every other ProblemDetails (Program.cs's CustomizeProblemDetails).
    private static ValueTask WriteRejectionAsync(OnRejectedContext context, TimeSpan fallbackRetryAfter)
    {
        HttpContext httpContext = context.HttpContext;

        TimeSpan retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan reported)
            ? reported
            : fallbackRetryAfter;

        // Whole seconds, rounded up: a client that waits the rounded-down value is rejected again.
        httpContext.Response.Headers.RetryAfter =
            ((int) Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);

        IProblemDetailsService problemDetails = httpContext.RequestServices.GetRequiredService<IProblemDetailsService>();

        return problemDetails.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails =
            {
                Status = httpContext.Response.StatusCode,
                Title = RejectionTitle,
                Detail = "This caller has used up its request allowance. Retry after the number of seconds in the Retry-After header.",
            },
        });
    }
}
