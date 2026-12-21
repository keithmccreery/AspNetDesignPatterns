using System.Reflection;

using KAM.Common.Database;
using KAM.Common.Tests.TestSupport;

using Microsoft.Data.Sqlite;

namespace KAM.Common.Tests.Database;

/// <summary>
/// <see cref="SqlScriptMigrator"/> against the scripts embedded from this folder's
/// <c>Scripts/Good</c> and <c>Scripts/Broken</c>, on a real in-memory SQLite database.
/// </summary>
[TestFixture]
public class SqlScriptMigratorTests
{
    // Embedded-resource names follow the folder, which follows this namespace, so derive them
    // rather than repeat a string that goes stale when the folder moves.
    private static readonly string Good = typeof(SqlScriptMigratorTests).Namespace + ".Scripts.Good.";
    private static readonly string Broken = typeof(SqlScriptMigratorTests).Namespace + ".Scripts.Broken.";

    private static readonly Assembly ScriptAssembly = typeof(SqlScriptMigratorTests).Assembly;

    private InMemorySqliteDatabase _database = null!;

    [SetUp]
    public void SetUp() => _database = new InMemorySqliteDatabase();

    [TearDown]
    public void TearDown() => _database.Dispose();

    private async Task<IReadOnlyList<string>> ApplyAsync(string prefix)
    {
        await using SqliteConnection connection = new(_database.ConnectionString);
        await connection.OpenAsync();
        return await SqlScriptMigrator.ApplyAsync(connection, ScriptAssembly, prefix, TimeProvider.System, CancellationToken.None);
    }

    [Test]
    public async Task Applies_every_sql_script_in_order_and_records_it()
    {
        // Act
        IReadOnlyList<string> applied = await ApplyAsync(Good);

        // Assert
        applied.Should().Equal("001_create.sql", "002_seed.sql");
        _database.Scalar<int>("SELECT COUNT(*) FROM things;").Should().Be(2);
        _database.Scalar<int>("SELECT COUNT(*) FROM schema_versions;").Should().Be(2);
    }

    [Test]
    public async Task Running_again_applies_nothing()
    {
        // Arrange
        await ApplyAsync(Good);

        // Act
        IReadOnlyList<string> secondRun = await ApplyAsync(Good);

        // Assert
        secondRun.Should().BeEmpty();
        _database.Scalar<int>("SELECT COUNT(*) FROM things;").Should().Be(2);
    }

    [Test]
    public async Task A_failing_script_is_rolled_back_whole_and_not_recorded()
    {
        // Arrange
        Func<Task> act = () => ApplyAsync(Broken);

        // Act & Assert
        await act.Should().ThrowAsync<SqliteException>();
        _database.Scalar<string>("SELECT group_concat(script) FROM schema_versions;").Should().Be("001_create.sql");
        _database.Scalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE name = 'half_done';").Should().Be(0);
    }

    [Test]
    public void A_blank_resource_prefix_is_rejected_at_the_call_not_when_awaited()
    {
        // Arrange — the task is discarded, never awaited: only an eager throw can fail this test
        using SqliteConnection connection = new(_database.ConnectionString);
        Action act = () => _ = SqlScriptMigrator.ApplyAsync(connection, ScriptAssembly, " ", TimeProvider.System, CancellationToken.None);

        // Act & Assert
        act.Should().Throw<ArgumentException>().WithParameterName("resourcePrefix");
    }
}
