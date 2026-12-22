using System.Net.Http.Headers;

using KAM.Common.Telemetry;

using Microsoft.Extensions.DependencyInjection;

namespace AspNetDesignPatterns.Api.Tests.Integration;

/// <summary>
/// <c>ConfigureHttpClientDefaults</c> in <c>Program.cs</c> applies to every client the app
/// creates; this checks what an upstream provider sees in the <c>User-Agent</c>.
/// </summary>
[TestFixture]
public class HttpClientDefaultsTests
{
    [Test]
    public void Every_client_sends_the_same_name_and_version_the_telemetry_reports()
    {
        // Arrange — the values come from the entry assembly unless configured: the app's
        // Nerdbank.GitVersioning version in a real run, the test host's under test.
        IHttpClientFactory factory = GlobalTestSetup.Factory.Services.GetRequiredService<IHttpClientFactory>();
        TelemetrySettings unconfigured = new();

        // Act
        using HttpClient client = factory.CreateClient();
        ProductHeaderValue? product = client.DefaultRequestHeaders.UserAgent.Single().Product;

        // Assert
        using (new AssertionScope())
        {
            product.Should().NotBeNull();
            product!.Name.Should().Be(TelemetryExtensions.ResolveServiceName(unconfigured));
            product.Version.Should().Be(TelemetryExtensions.ResolveServiceVersion(unconfigured));
            product.Version.Should().NotBe("1.0", "the version is computed, not a hand-maintained literal");
        }
    }
}
