using Npgsql;
using Testcontainers.PostgreSql;

namespace AppTemplate.Api.IntegrationTests.Infrastructure;

public sealed class DatabaseServer(string database) : IAsyncDisposable
{
    internal const string Image =
        "postgres:19.0-alpine3.24@sha256:cac45fb483caee3668946088a1c0532db89d5285c28dbfeac889b4068296e06f";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(Image)
        .WithDatabase(database)
        .WithUsername("apptemplate_tests")
        .WithPassword("apptemplate_tests")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public Task StartAsync(CancellationToken cancellationToken) => _container.StartAsync(cancellationToken);

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    internal static string Table(string schema, string table) => $"{schema}.\"{table}\"";

    internal static object Value(Guid value) => value;

    internal static object Value(DateTimeOffset value) => value;

    internal static string Literal(Guid value) => $"'{value}'";

    internal static string Literal(DateTimeOffset value) => $"'{value:O}'";

    internal static string SessionsSql(string applicationName) =>
        $"SELECT count(*) FROM pg_stat_activity WHERE usename = current_user AND application_name = '{applicationName}'";

    internal static Exception TransientFault() =>
        new NpgsqlException("Injected: the connection was lost.", new TimeoutException());

    internal static string SchemasSql =>
        "SELECT DISTINCT table_schema FROM information_schema.tables WHERE table_type = 'BASE TABLE'";

    internal static string HistorySchemasSql(string historyTable) =>
        $"SELECT table_schema FROM information_schema.tables WHERE table_name = '{historyTable}' ORDER BY table_schema";

    internal static string TablesSql(IEnumerable<string> schemas, IEnumerable<string> keptTables) =>
        $"""
        SELECT '"' || table_schema || '"."' || table_name || '"'
        FROM information_schema.tables
        WHERE table_schema IN ({string.Join(", ", schemas.Select(schema => $"'{schema}'"))})
          AND table_type = 'BASE TABLE'
          AND table_name NOT IN ({string.Join(", ", keptTables.Select(table => $"'{table}'"))})
        ORDER BY table_schema, table_name
        """;

    internal static string ResetSql(IEnumerable<string> tables) =>
        $"TRUNCATE TABLE {string.Join(", ", tables)} RESTART IDENTITY CASCADE";
}
