using System.Text.Json;

using KAM.Common.HealthChecks;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace KAM.Common.Tests.HealthChecks;

[TestFixture]
public class HealthCheckResponseWriterTests
{
    private static HealthReport Report()
    {
        Dictionary<string, HealthReportEntry> entries = new(StringComparer.Ordinal)
        {
            ["weather-provider"] = new HealthReportEntry(
                status: HealthStatus.Degraded,
                description: "open-meteo is unreachable.",
                duration: TimeSpan.FromMilliseconds(42),
                exception: new HttpRequestException("no such host"),
                data: null,
                tags: ["ready"]),
        };

        return new HealthReport(entries, HealthStatus.Degraded, TimeSpan.FromMilliseconds(55));
    }

    // No JSON registration of any kind by default: the writer must work in any app that maps the
    // health checks, not only one that registered a JsonSerializerOptions singleton.
    private static async Task<JsonElement> WriteAndParseAsync(
        HealthReport report,
        bool includeDetails = true,
        Action<IServiceCollection>? configure = null)
    {
        ServiceCollection services = new();
        configure?.Invoke(services);

        DefaultHttpContext context = new() { RequestServices = services.BuildServiceProvider() };
        context.Response.Body = new MemoryStream();

        await HealthCheckResponseWriter.WriteAsync(context, report, includeDetails);

        context.Response.Body.Seek(0, SeekOrigin.Begin);
        using StreamReader reader = new(context.Response.Body);
        return JsonDocument.Parse(await reader.ReadToEndAsync(context.RequestAborted)).RootElement;
    }

    [Test]
    public async Task Writes_the_overall_status_and_total_duration()
    {
        // Arrange & Act
        JsonElement json = await WriteAndParseAsync(Report());

        // Assert
        using (new AssertionScope())
        {
            json.GetProperty("status").GetString().Should().Be("Degraded");
            json.GetProperty("totalDurationMs").GetDouble().Should().BeApproximately(55, 0.001);
        }
    }

    [Test]
    public async Task Writes_one_entry_per_check_with_status_duration_and_tags()
    {
        // Arrange & Act
        JsonElement json = await WriteAndParseAsync(Report());

        // Assert
        JsonElement entry = json.GetProperty("entries").GetProperty("weather-provider");

        using (new AssertionScope())
        {
            entry.GetProperty("status").GetString().Should().Be("Degraded");
            entry.GetProperty("durationMs").GetDouble().Should().BeApproximately(42, 0.001);
            entry.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).Should().Equal("ready");
        }
    }

    [Test]
    public async Task Includes_the_description_and_exception_message_when_details_are_on()
    {
        // Arrange & Act
        JsonElement json = await WriteAndParseAsync(Report(), includeDetails: true);

        // Assert
        JsonElement entry = json.GetProperty("entries").GetProperty("weather-provider");

        using (new AssertionScope())
        {
            entry.GetProperty("description").GetString().Should().Be("open-meteo is unreachable.");
            entry.GetProperty("error").GetString().Should().Be("no such host");
        }
    }

    [Test]
    public async Task Omits_the_description_and_exception_message_when_details_are_off()
    {
        // Arrange & Act — /health/ready is anonymous; Exception.Message can carry a hostname,
        // port, or connection-string fragment for a check this file didn't anticipate.
        JsonElement json = await WriteAndParseAsync(Report(), includeDetails: false);

        // Assert
        JsonElement entry = json.GetProperty("entries").GetProperty("weather-provider");

        using (new AssertionScope())
        {
            entry.TryGetProperty("description", out _).Should().BeFalse();
            entry.TryGetProperty("error", out _).Should().BeFalse();
        }
    }

    [Test]
    public async Task Uses_the_apps_HTTP_JSON_options()
    {
        // Arrange & Act
        JsonElement json = await WriteAndParseAsync(
            Report(),
            configure: services => services.ConfigureHttpJsonOptions(options =>
                options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower));

        // Assert
        json.TryGetProperty("total_duration_ms", out _).Should().BeTrue("the writer follows the app's JSON settings");
    }

    [Test]
    public async Task Sets_a_json_content_type()
    {
        // Arrange
        DefaultHttpContext context = new() { RequestServices = new ServiceCollection().BuildServiceProvider() };
        context.Response.Body = new MemoryStream();

        // Act
        await HealthCheckResponseWriter.WriteAsync(context, Report(), includeDetails: true);

        // Assert
        context.Response.ContentType.Should().StartWith("application/json");
    }
}
