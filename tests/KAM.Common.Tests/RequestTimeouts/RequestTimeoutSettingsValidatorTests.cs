using FluentValidation.TestHelper;

using KAM.Common.RequestTimeouts;

namespace KAM.Common.Tests.RequestTimeouts;

[TestFixture]
public class RequestTimeoutSettingsValidatorTests
{
    private readonly RequestTimeoutSettingsValidator _validator = new();

    [Test]
    public void Positive_limits_are_valid()
    {
        // Arrange & Act
        TestValidationResult<RequestTimeoutSettings> result = _validator.TestValidate(new RequestTimeoutSettings
        {
            Default = TimeSpan.FromSeconds(10),
            Policies = new() { ["Slow"] = TimeSpan.FromSeconds(30) },
        });

        // Assert
        result.ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void A_default_that_is_not_positive_is_rejected(int seconds)
    {
        // Arrange & Act
        TestValidationResult<RequestTimeoutSettings> result = _validator.TestValidate(
            new RequestTimeoutSettings { Default = TimeSpan.FromSeconds(seconds) });

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.Default);
    }

    [Test]
    public void A_named_policy_that_is_not_positive_is_rejected_by_name()
    {
        // Arrange & Act
        TestValidationResult<RequestTimeoutSettings> result = _validator.TestValidate(new RequestTimeoutSettings
        {
            Policies = new() { ["Fine"] = TimeSpan.FromSeconds(5), ["Broken"] = TimeSpan.Zero },
        });

        // Assert
        result.Errors.Should().ContainSingle()
            .Which.ErrorMessage.Should().Contain("'Broken'");
    }
}
