using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.Extensions.Options;

namespace KAM.Common.RequestTimeouts;

/// <summary>
/// Registers the framework's request-timeout policies from <see cref="RequestTimeoutSettings"/>:
/// the default policy every endpoint gets, plus every named one. A timed-out request is answered
/// with a 504 <c>ProblemDetails</c>, the same shape as every other error the API returns.
/// </summary>
public static class RequestTimeoutExtensions
{
    /// <summary>The title of the <c>ProblemDetails</c> a timed-out request is answered with.</summary>
    public const string TimeoutTitle = "The request took too long.";

    /// <summary>
    /// Registers <c>AddRequestTimeouts()</c> and configures <see cref="RequestTimeoutOptions"/>
    /// lazily from <see cref="RequestTimeoutSettings"/>, so options validation
    /// (<c>ValidateOnStart</c>) still governs whether the app is allowed to start. Pair it with
    /// <c>app.UseRequestTimeouts()</c>, after <c>UseAuthorization()</c>.
    /// </summary>
    public static IServiceCollection AddConfiguredRequestTimeouts(this IServiceCollection services)
    {
        services.AddRequestTimeouts();

        services.AddOptions<RequestTimeoutOptions>()
            .Configure<IOptions<RequestTimeoutSettings>>((options, settingsAccessor) =>
            {
                RequestTimeoutSettings settings = settingsAccessor.Value;

                options.DefaultPolicy = CreatePolicy(settings.Default);

                foreach ((string name, TimeSpan timeout) in settings.Policies)
                {
                    options.AddPolicy(name, CreatePolicy(timeout));
                }
            })
            // Forces the Configure<> callback to run at startup rather than on the first
            // request, the same guarantee every SettingsBase<T> makes.
            .ValidateOnStart();

        return services;
    }

    private static RequestTimeoutPolicy CreatePolicy(TimeSpan timeout) => new()
    {
        Timeout = timeout,
        TimeoutStatusCode = StatusCodes.Status504GatewayTimeout,
        WriteTimeoutResponse = WriteTimeoutProblemAsync,
    };

    // Written through IProblemDetailsService, not by hand, so the response gets the same
    // "instance" and "traceId" as every other ProblemDetails (Program.cs's CustomizeProblemDetails).
    private static async Task WriteTimeoutProblemAsync(HttpContext context)
    {
        IProblemDetailsService problemDetails = context.RequestServices.GetRequiredService<IProblemDetailsService>();

        await problemDetails.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails =
            {
                Status = context.Response.StatusCode,
                Title = TimeoutTitle,
                Detail = "The request ran past its time limit, so the server stopped working on it.",
            },
        });
    }
}
