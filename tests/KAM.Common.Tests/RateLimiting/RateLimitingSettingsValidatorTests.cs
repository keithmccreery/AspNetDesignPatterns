using FluentValidation.TestHelper;

using KAM.Common.RateLimiting;

namespace KAM.Common.Tests.RateLimiting;

[TestFixture]
public class RateLimitingSettingsValidatorTests
{
    private readonly RateLimitingSettingsValidator _validator = new();

    [Test]
    public void The_defaults_and_a_valid_named_policy_are_valid()
    {
        // Arrange & Act
        TestValidationResult<RateLimitingSettings> result = _validator.TestValidate(new RateLimitingSettings
        {
            Policies = new() { ["Strict"] = new SlidingWindowSettings { PermitLimit = 5 } },
        });

        // Assert
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void A_default_with_no_permits_is_rejected()
    {
        // Arrange & Act
        TestValidationResult<RateLimitingSettings> result = _validator.TestValidate(
            new RateLimitingSettings { Default = new SlidingWindowSettings { PermitLimit = 0 } });

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.Default.PermitLimit);
    }

    [Test]
    public void A_default_with_no_window_is_rejected()
    {
        // Arrange & Act
        TestValidationResult<RateLimitingSettings> result = _validator.TestValidate(
            new RateLimitingSettings { Default = new SlidingWindowSettings { Window = TimeSpan.Zero } });

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.Default.Window);
    }

    [Test]
    public void A_default_with_no_segments_is_rejected()
    {
        // Arrange & Act
        TestValidationResult<RateLimitingSettings> result = _validator.TestValidate(
            new RateLimitingSettings { Default = new SlidingWindowSettings { SegmentsPerWindow = 0 } });

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.Default.SegmentsPerWindow);
    }

    [Test]
    public void An_invalid_named_policy_is_rejected_by_name()
    {
        // Arrange & Act
        TestValidationResult<RateLimitingSettings> result = _validator.TestValidate(new RateLimitingSettings
        {
            Policies = new()
            {
                ["Fine"] = new SlidingWindowSettings(),
                ["Broken"] = new SlidingWindowSettings { Window = TimeSpan.Zero },
            },
        });

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.ErrorMessage.Should().Contain("'Broken'");
    }
}
