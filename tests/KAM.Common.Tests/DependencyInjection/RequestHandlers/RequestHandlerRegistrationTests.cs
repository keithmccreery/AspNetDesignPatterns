using KAM.Common.DependencyInjection.RequestHandlers;
using KAM.Common.Results;

using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

namespace KAM.Common.Tests.DependencyInjection.RequestHandlers;

[TestFixture]
public class RequestHandlerRegistrationTests
{
    public sealed record Ping(int N);

    public sealed class PingHandler : IRequestHandler<Ping, int>
    {
        public Task<Result<int>> HandleAsync(Ping request, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success(request.N));
    }

    private static readonly System.Reflection.Assembly ThisAssembly = typeof(RequestHandlerRegistrationTests).Assembly;

    [Test]
    public void AddRequestHandlers_registers_closed_handler_interfaces_as_scoped()
    {
        // Arrange
        ServiceCollection services = new();

        // Act
        services.AddRequestHandlers(ThisAssembly);

        // Assert
        using (new AssertionScope())
        {
            IRequestHandler<Ping, int>? handler = services.BuildServiceProvider().GetService<IRequestHandler<Ping, int>>();
            handler.Should().BeOfType<PingHandler>();
            services.First(d => d.ServiceType == typeof(IRequestHandler<Ping, int>)).Lifetime
                .Should().Be(ServiceLifetime.Scoped);
        }
    }

    [Test]
    public void AddRequestHandlers_with_no_assemblies_falls_back_to_the_calling_assembly()
    {
        // Arrange — see DependencyRegistrationTests's equivalent test for why this matters.
        ServiceCollection services = new();

        // Act
        services.AddRequestHandlers();

        // Assert
        services.BuildServiceProvider().GetService<IRequestHandler<Ping, int>>().Should().BeOfType<PingHandler>();
    }

    [Test]
    public void AddRequestHandlers_is_idempotent()
    {
        // Arrange
        ServiceCollection services = new();

        // Act
        services.AddRequestHandlers(ThisAssembly);
        services.AddRequestHandlers(ThisAssembly, ThisAssembly);

        // Assert
        services.Count(d => d.ServiceType == typeof(IRequestHandler<Ping, int>)).Should().Be(1);
    }

    [Test]
    public void AddRequestHandlers_fails_fast_when_a_request_already_has_a_different_handler()
    {
        // Arrange — a second handler class in this assembly would break every scan here, so the
        // competing handler is an already-registered instance instead.
        ServiceCollection services = new();
        services.AddSingleton(Substitute.For<IRequestHandler<Ping, int>>());

        // Act
        Action act = () => services.AddRequestHandlers(ThisAssembly);

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*IRequestHandler<Ping, Int32>*PingHandler*exactly one handler*");
    }
}
