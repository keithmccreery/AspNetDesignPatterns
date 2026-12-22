using FluentValidation;

namespace KAM.Common.RateLimiting;

/// <summary>
/// Validates <see cref="RateLimitingSettings"/>: every limit needs at least one request, a
/// positive window and at least one segment. The framework would otherwise throw when it builds
/// the first caller's limiter, on that caller's first request, rather than at startup.
/// </summary>
internal sealed class RateLimitingSettingsValidator : AbstractValidator<RateLimitingSettings>
{
    public RateLimitingSettingsValidator()
    {
        RuleFor(x => x.Default).SetValidator(new SlidingWindowSettingsValidator());

        RuleForEach(x => x.Policies)
            .Must(policy => SlidingWindowSettingsValidator.IsValid(policy.Value))
            .WithMessage((_, policy) =>
                $"Rate limit policy '{policy.Key}' needs a PermitLimit and SegmentsPerWindow of at least 1, and a Window greater than zero.");
    }
}

internal sealed class SlidingWindowSettingsValidator : AbstractValidator<SlidingWindowSettings>
{
    public SlidingWindowSettingsValidator()
    {
        RuleFor(x => x.PermitLimit).GreaterThanOrEqualTo(1);
        RuleFor(x => x.Window).GreaterThan(TimeSpan.Zero);
        RuleFor(x => x.SegmentsPerWindow).GreaterThanOrEqualTo(1);
    }

    public static bool IsValid(SlidingWindowSettings settings) =>
        settings.PermitLimit >= 1 && settings.Window > TimeSpan.Zero && settings.SegmentsPerWindow >= 1;
}
