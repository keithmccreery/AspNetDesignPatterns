using FluentValidation;
using FluentValidation.Results;

namespace KAM.Common.FluentValidations;

/// <summary>
/// Endpoint filter that runs the registered <see cref="IValidator{T}"/> against the
/// <typeparamref name="TRequest"/> argument before the handler executes. A failure
/// short-circuits to a 400 validation <c>ProblemDetails</c>, so handlers never receive
/// an invalid request and never contain validation plumbing.
/// </summary>
public sealed class ValidationFilter<TRequest> : IEndpointFilter
{
    private readonly IValidator<TRequest>? _validator;

    /// <param name="validator">The request's validator; <see langword="null"/> when none is registered, so the filter passes every request through.</param>
    public ValidationFilter(IValidator<TRequest>? validator = null) => _validator = validator;

    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        if (_validator is null)
        {
            return await next(context);
        }

        TRequest? request = context.Arguments.OfType<TRequest>().FirstOrDefault();
        if (request is null)
        {
            return await next(context);
        }

        ValidationResult validation = await _validator.ValidateAsync(request, context.HttpContext.RequestAborted);
        if (validation.IsValid)
        {
            return await next(context);
        }

        Dictionary<string, string[]> failures = validation.Errors
            .GroupBy(e => e.PropertyName, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray(), StringComparer.Ordinal);

        return new ValidationError(failures).ToProblem();
    }
}
