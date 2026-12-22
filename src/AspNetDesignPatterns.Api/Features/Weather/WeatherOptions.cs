using AspNetDesignPatterns.Api.Features.Weather.Forecast;

using FluentValidation;

namespace AspNetDesignPatterns.Api.Features.Weather;

/// <summary>
/// Weather feature settings, bound from the "Weather" section of <c>appsettings.json</c>.
/// </summary>
/// <remarks>
/// A <see cref="WeatherOptionsValidator"/> is registered, so <see cref="SettingsBase{T}"/>
/// validates this with FluentValidation — the primary path (contrast with
/// <see cref="KAM.Common.Authentication.JwtOptions"/>, which has no validator and falls back to DataAnnotations).
/// </remarks>
public sealed class WeatherOptions : SettingsBase<WeatherOptions>, ISettingsSection
{
    public static string Section => "Weather";

    /// <summary>Base address of the open-meteo forecast API.</summary>
    public string BaseAddress { get; init; } = "https://api.open-meteo.com";

    /// <summary>Timeout for a single attempt (Polly's per-attempt timeout); a timed-out attempt is retried.</summary>
    public TimeSpan AttemptTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Timeout for the whole call, every retry included (Polly's total request timeout). Keep it
    /// below the forecast endpoint's own request timeout (<see cref="WeatherTimeouts.WeatherForecast"/>),
    /// or that timeout cuts the retries short and this one never fires.
    /// </summary>
    public TimeSpan TotalRequestTimeout { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Upper bound on the forecast window a caller may request — enforced by
    /// <see cref="GetForecastRequestValidator"/>. Can only be lowered from open-meteo's own limit.
    /// </summary>
    public int MaxForecastDays { get; init; } = 16;
}

internal sealed class WeatherOptionsValidator : AbstractValidator<WeatherOptions>
{
    public WeatherOptionsValidator()
    {
        RuleFor(x => x.BaseAddress)
            .NotEmpty()
            .Must(uri => Uri.TryCreate(uri, UriKind.Absolute, out _))
            .WithMessage("BaseAddress must be an absolute URI.");

        RuleFor(x => x.AttemptTimeout)
            .GreaterThan(TimeSpan.Zero)
            .LessThanOrEqualTo(TimeSpan.FromSeconds(30));

        // A total no longer than one attempt would leave no time for a retry.
        RuleFor(x => x.TotalRequestTimeout)
            .GreaterThan(x => x.AttemptTimeout)
            .LessThanOrEqualTo(TimeSpan.FromMinutes(2));

        // 16 is open-meteo's own maximum: config may narrow the window, never widen it past that.
        RuleFor(x => x.MaxForecastDays).InclusiveBetween(1, 16);
    }
}
