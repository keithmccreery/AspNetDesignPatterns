using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.Mvc;

namespace AspNetDesignPatterns.Api.Tests.Integration;

/// <summary>
/// A request the framework can't bind reaches <c>GlobalExceptionHandler</c> as a
/// <see cref="Microsoft.AspNetCore.Http.BadHttpRequestException"/>; the client must see the
/// 400 it is, not a 500.
/// </summary>
[TestFixture]
public class MalformedRequestTests
{
    [Test]
    public async Task A_missing_JSON_body_is_a_400_ProblemDetails_not_a_500()
    {
        // Arrange — the dev-token endpoint takes a JSON body and allows anonymous callers
        using HttpClient client = GlobalTestSetup.Factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.PostAsync("/api/v1/auth/token", content: null);

        // Assert
        using (new AssertionScope())
        {
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
            problem!.Status.Should().Be(400);
            problem.Type.Should().Contain("rfc9110");
            problem.Detail.Should().NotContain("parameter");
        }
    }
}
