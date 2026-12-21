using AspNetDesignPatterns.Api.Features.Library.Services;

using KAM.Common.OpenApi;

using Microsoft.AspNetCore.OpenApi;

using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AspNetDesignPatterns.Api.Features.Library;

/// <summary>
/// Library-feature DI: the service (<see cref="ILibraryService"/>) and the slice-wide OpenAPI
/// id schemas. Its database (connection factory, unit of work, repository, migrations,
/// health check) registers itself from <c>Services/LibraryDatabase/LibraryDatabaseDependencies</c>,
/// so nothing at the slice root knows the database is SQLite. Discovered via <see cref="IDependency"/>.
/// </summary>
internal sealed class LibraryDependencies : IDependency
{
    public void RegisterServices(IServiceCollection services)
    {
        services.AddScoped<ILibraryService, LibraryService>();
        services.TryAddSingleton(TimeProvider.System);

        // Every OpenAPI document (one per API version): document the typed ids as the plain
        // integers they are on the wire (KAM.Common's StronglyTypedIdSchemaTransformer).
        services.ConfigureAll<OpenApiOptions>(options => options.AddStronglyTypedIds(typeof(BookId), typeof(LoanId)));
    }
}
