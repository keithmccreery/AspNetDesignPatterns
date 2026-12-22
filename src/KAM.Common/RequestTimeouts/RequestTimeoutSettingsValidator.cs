using FluentValidation;

namespace KAM.Common.RequestTimeouts;

/// <summary>
/// Validates <see cref="RequestTimeoutSettings"/>: every limit must be positive. A zero or
/// negative <c>TimeSpan</c> would make the framework throw when the first request arrives,
/// long after a bad deploy has gone out; this fails at startup instead.
/// </summary>
internal sealed class RequestTimeoutSettingsValidator : AbstractValidator<RequestTimeoutSettings>
{
    public RequestTimeoutSettingsValidator()
    {
        RuleFor(x => x.Default).GreaterThan(TimeSpan.Zero);

        RuleForEach(x => x.Policies)
            .Must(policy => policy.Value > TimeSpan.Zero)
            .WithMessage((_, policy) => $"Request timeout policy '{policy.Key}' must be greater than zero.");
    }
}
