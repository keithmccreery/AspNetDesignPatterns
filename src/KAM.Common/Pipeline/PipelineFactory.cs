namespace KAM.Common.Pipeline;

/// <inheritdoc cref="IPipelineFactory" />
public sealed class PipelineFactory : IPipelineFactory
{
    private readonly IServiceProvider _serviceProvider;

    public PipelineFactory(IServiceProvider serviceProvider) =>
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));

    public IPipelineBuilder<TContext> CreateBuilder<TContext>() =>
        new PipelineBuilder<TContext>(_serviceProvider);
}
