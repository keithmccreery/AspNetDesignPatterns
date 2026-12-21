using FluentValidation;

using KAM.Common.DependencyInjection.Dependencies;
using KAM.Common.DependencyInjection.Endpoints;
using KAM.Common.DependencyInjection.RequestHandlers;
using KAM.Common.DependencyInjection.Settings;
using KAM.Common.Pipeline;

using Microsoft.Extensions.Diagnostics.HealthChecks;

using NetArchTest.Rules;

namespace AspNetDesignPatterns.Api.Tests.Architecture;

/// <summary>
/// An architecture rule over an empty type set passes vacuously — a typo in a namespace
/// string or an interface NetArchTest cannot resolve would make a rule silently meaningless.
/// These tests assert the predicates the other fixtures rely on actually select something.
/// </summary>
[TestFixture]
public class SanityTests
{
    [Test]
    public void The_feature_slices_are_discovered()
    {
        // Arrange & Act & Assert
        ArchitectureRules.FeatureNamespaces.Should().Contain(
            [ArchitectureRules.FeaturesNamespace + ".Weather", ArchitectureRules.FeaturesNamespace + ".Library"]);
    }

    [TestCase(typeof(IEndpoint))]
    [TestCase(typeof(IDependency))]
    [TestCase(typeof(IHealthCheck))]
    [TestCase(typeof(IRequestHandler<,>))]
    [TestCase(typeof(IPipelineStep<>))]
    public void The_role_interface_is_implemented_by_at_least_one_production_type(Type roleInterface)
    {
        // Arrange & Act
        IEnumerable<Type> matches = ArchitectureRules.InProductionCode()
            .That().ImplementInterface(roleInterface)
            .GetTypes();

        // Assert
        matches.Should().NotBeEmpty("the naming rule for {0} would otherwise pass vacuously", roleInterface.Name);
    }

    [TestCase(typeof(SettingsBase<>))]
    [TestCase(typeof(AbstractValidator<>))]
    public void The_role_base_class_is_inherited_by_at_least_one_production_type(Type roleBase)
    {
        // Arrange & Act
        IEnumerable<Type> matches = ArchitectureRules.InProductionCode()
            .That().Inherit(roleBase)
            .GetTypes();

        // Assert
        matches.Should().NotBeEmpty("the naming rule for {0} would otherwise pass vacuously", roleBase.Name);
    }

    [TestCase("Service")]
    [TestCase("Handler")]
    [TestCase("Client")]
    [TestCase("Repository")]
    [TestCase("Request")]
    [TestCase("Response")]
    public void At_least_one_feature_type_is_named_with_each_role_suffix(string suffix)
    {
        // Arrange & Act
        IEnumerable<Type> matches = ArchitectureRules.InProductionCode()
            .That().ResideInNamespaceStartingWith(ArchitectureRules.FeaturesNamespace)
            .And().HaveNameEndingWith(suffix, StringComparison.Ordinal)
            .GetTypes();

        // Assert
        matches.Should().NotBeEmpty("the layer rules for '…{0}' would otherwise pass vacuously", suffix);
    }

    [Test]
    public void The_services_folders_and_their_gateway_sub_folders_are_discovered()
    {
        // Arrange & Act
        IEnumerable<string?> namespaces = ArchitectureRules.InProductionCode()
            .That().ResideInNamespaceMatching(ArchitectureRules.ServiceFolderNamespacePattern)
            .GetTypes()
            .Select(type => type.Namespace)
            .Distinct(StringComparer.Ordinal);

        // Assert — a typo in the pattern would make the service-folder rule pass vacuously.
        namespaces.Should().Contain(
            [
                ArchitectureRules.FeaturesNamespace + ".Weather.Services",
                ArchitectureRules.FeaturesNamespace + ".Weather.Services.OpenMeteo",
                ArchitectureRules.FeaturesNamespace + ".Library.Services",
                ArchitectureRules.FeaturesNamespace + ".Library.Services.LibraryDatabase",
            ]);
    }
}
