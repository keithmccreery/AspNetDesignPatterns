using Dapper;

using KAM.Common.Data;
using KAM.Common.DependencyInjection;

using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AspNetDesignPatterns.Api.Features.Library.Services.LibraryDatabase;

/// <summary>
/// The Library database's DI: the SQLite connection factory, the Dapper type handlers, the unit
/// of work, the repository, schema migration at startup, and the readiness check. Everything
/// that knows the database is SQLite registers here, so moving to another database changes only
/// this folder. Discovered via <see cref="IDependency"/>.
/// </summary>
internal sealed class LibraryDatabaseDependencies : IDependency
{
    public void RegisterServices(IServiceCollection services)
    {
        // Process-wide Dapper settings; re-adding replaces the same handler, so this is idempotent.
        SqlMapper.AddTypeHandler(new DateTimeOffsetTypeHandler());
        SqlMapper.AddTypeHandler(new IdTypeHandler<BookId>(value => new BookId(value), id => id.Value));
        SqlMapper.AddTypeHandler(new IdTypeHandler<LoanId>(value => new LoanId(value), id => id.Value));

        services.TryAddSingleton<IDbConnectionFactory, SqliteConnectionFactory>();
        services.AddUnitOfWork();
        services.AddScoped<ILibraryRepository, LibraryRepository>();

        services.AddHostedService<LibraryDatabaseInitializer>();

        // Unhealthy, not Degraded (contrast WeatherProviderHealthCheck): this is the app's own
        // database, and a down database means the instance can't serve its writes.
        services.AddHealthChecks().AddCheck<LibraryDatabaseHealthCheck>(
            "library-database",
            failureStatus: HealthStatus.Unhealthy,
            tags: [KAM.Common.HealthChecks.HealthCheckTag.Ready]);
    }
}
