using AspNetDesignPatterns.Api.Features.Library.Services.LibraryDatabase;
using AspNetDesignPatterns.Api.Features.Weather.Services.OpenMeteo;

namespace AspNetDesignPatterns.Api.Tests.Architecture;

// Deliberate violations, so the gateway rules' can-fail checks in ConventionTests have something
// to find: production code has none. Only those checks look at the test assembly.

/// <summary>Uses a repository directly from outside <c>Services/</c>, as a handler must not.</summary>
internal sealed class ReachesPastTheServiceFixture
{
    private readonly ILibraryRepository _repository;

    public ReachesPastTheServiceFixture(ILibraryRepository repository) => _repository = repository;

    public ILibraryRepository Repository() => _repository;
}

/// <summary>A "service" over two gateways, which should be two services composed above them.</summary>
internal sealed class TwoGatewayServiceFixture
{
    private readonly ILibraryRepository _repository;
    private readonly IWeatherClient _client;

    public TwoGatewayServiceFixture(ILibraryRepository repository, IWeatherClient client)
    {
        _repository = repository;
        _client = client;
    }

    public object[] Gateways() => [_repository, _client];
}
